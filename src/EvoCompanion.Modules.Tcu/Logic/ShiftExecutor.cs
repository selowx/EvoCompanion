using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Modules;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class ShiftExecutor
{
    public const string ActionShiftUp = "tcu.shift_up";
    public const string ActionShiftDown = "tcu.shift_down";
    private const double FailureSuspendSeconds = 2.0;

    private ShiftDecisionKind _activeDirection;
    private int _remainingSteps;
    private int _stepOriginGear;
    private int? _heldSlotGear;
    private double _nextPulseAt = double.NegativeInfinity;
    private double _suspendedUntil = double.NegativeInfinity;

    private int _lastFailedUpGear = int.MinValue;
    private int _consecutiveUpFails;
    private long _pendingRequestId;

    public bool IsPending { get; private set; }
    public bool IsBusy => IsPending || _remainingSteps > 0;
    public int ExpectedGear { get; private set; }
    public int? HeldSlotGear => _heldSlotGear;
    public double PendingUntil { get; private set; } = double.NegativeInfinity;
    public double LastShiftTime { get; private set; } = -100.0;
    public double LastUpshiftTime { get; private set; } = -100.0;
    public int ShiftCount { get; private set; }

    public bool IsSuspended(double now) => now < _suspendedUntil;

    public bool WasPendingOrRecent(double now, double windowSeconds = 0.5) =>
        IsBusy || (now - LastShiftTime <= windowSeconds);

    public static string? GetSlotActionId(int gear) => gear switch
    {
        -1 => "tcu.slot_R",
        >= 1 and <= 8 => $"tcu.slot_{gear}",
        _ => null
    };

    public bool TryStart(
        ShiftDecision decision,
        int currentGear,
        double now,
        TcuSettings settings,
        IActionSink actions)
    {
        if (decision.Kind == ShiftDecisionKind.None || decision.Steps <= 0)
        {
            return false;
        }

        if (IsBusy || IsSuspended(now))
        {
            return false;
        }

        if (settings.OutputMode == TcuOutputMode.DirectSlot)
        {
            var delta = decision.Kind == ShiftDecisionKind.Up ? decision.Steps : -decision.Steps;
            var targetGear = Math.Clamp(currentGear + delta, -1, GearRatioLearner.MaxSupportedGear);
            StartDirectSlot(decision.Kind, currentGear, targetGear, now, settings, actions);
            return true;
        }

        _activeDirection = decision.Kind;
        _remainingSteps = decision.Steps;
        EmitNextSequentialStep(currentGear, now, settings, actions);
        return true;
    }

    public void ProcessFeedback(IReadOnlyList<ActionFeedback> feedback)
    {
        if (!IsPending || _pendingRequestId == 0 || feedback is null || feedback.Count == 0)
        {
            return;
        }

        for (var i = 0; i < feedback.Count; i++)
        {
            var fb = feedback[i];
            if (fb.RequestId != _pendingRequestId)
            {
                continue;
            }

            _pendingRequestId = 0;
            if (fb.Result == ActionResult.Dropped)
            {
                // Action was gated/dropped (e.g. Alt-Tab Foreground, KillSwitch, MasterDisabled, Unbound).
                // Cancel pending shift cleanly without counting toward LearnMaxGear or triggering a 2s fault suspend.
                IsPending = false;
                _remainingSteps = 0;
                _activeDirection = ShiftDecisionKind.None;
                _nextPulseAt = double.NegativeInfinity;
                PendingUntil = double.NegativeInfinity;
            }

            break;
        }
    }

    public void Update(
        int currentGear,
        double now,
        TcuSettings settings,
        IActionSink actions,
        IDiagnosticsSink? diagnostics = null,
        Action<int>? onMaxGearLearned = null,
        Action<int, int>? onShiftTimeout = null)
    {
        if (IsPending)
        {
            if (currentGear == ExpectedGear)
            {
                IsPending = false;
                _remainingSteps = Math.Max(0, _remainingSteps - 1);
                ShiftCount++;
                LastShiftTime = now;
                if (_activeDirection == ShiftDecisionKind.Up)
                {
                    LastUpshiftTime = now;
                    _consecutiveUpFails = 0;
                    _lastFailedUpGear = int.MinValue;
                }

                if (_remainingSteps > 0)
                {
                    _nextPulseAt = now + settings.InterPulse;
                }
                else
                {
                    _activeDirection = ShiftDecisionKind.None;
                }

                return;
            }

            if (now >= PendingUntil)
            {
                var failedDir = _activeDirection;
                var originGear = _stepOriginGear;

                IsPending = false;
                _remainingSteps = 0;
                _activeDirection = ShiftDecisionKind.None;

                if (failedDir == ShiftDecisionKind.Up && originGear >= 1)
                {
                    if (_lastFailedUpGear == originGear)
                    {
                        _consecutiveUpFails++;
                    }
                    else
                    {
                        _lastFailedUpGear = originGear;
                        _consecutiveUpFails = 1;
                    }

                    if (_consecutiveUpFails >= 2)
                    {
                        onMaxGearLearned?.Invoke(originGear);
                        _consecutiveUpFails = 0;
                        _lastFailedUpGear = int.MinValue;
                        return;
                    }
                }

                _suspendedUntil = now + FailureSuspendSeconds;
                onShiftTimeout?.Invoke(originGear, ExpectedGear);
                diagnostics?.Notify(
                    NotificationLevel.Warning,
                    "TCU shift pulse was not confirmed in time; suspending auto-shifts for 2 s.");
            }

            return;
        }

        if (_remainingSteps > 0 && now >= _nextPulseAt)
        {
            EmitNextSequentialStep(currentGear, now, settings, actions);
        }
    }

    public void Abort(IActionSink actions)
    {
        IsPending = false;
        _remainingSteps = 0;
        _activeDirection = ShiftDecisionKind.None;
        _nextPulseAt = double.NegativeInfinity;
        PendingUntil = double.NegativeInfinity;
        _pendingRequestId = 0;
        _heldSlotGear = null;
        actions.ReleaseAll();
    }

    public void Reset()
    {
        IsPending = false;
        _remainingSteps = 0;
        _activeDirection = ShiftDecisionKind.None;
        _heldSlotGear = null;
        _nextPulseAt = double.NegativeInfinity;
        PendingUntil = double.NegativeInfinity;
        _suspendedUntil = double.NegativeInfinity;
        _lastFailedUpGear = int.MinValue;
        _consecutiveUpFails = 0;
        _pendingRequestId = 0;
        LastShiftTime = -100.0;
        LastUpshiftTime = -100.0;
        ShiftCount = 0;
    }

    private void StartDirectSlot(
        ShiftDecisionKind direction,
        int currentGear,
        int targetGear,
        double now,
        TcuSettings settings,
        IActionSink actions)
    {
        // Release any previously held slot first so two slots are never held simultaneously
        if (_heldSlotGear is { } prev && prev != targetGear)
        {
            var prevId = GetSlotActionId(prev);
            if (prevId is not null)
            {
                actions.Release(prevId);
            }

            _heldSlotGear = null;
        }

        var nextId = GetSlotActionId(targetGear);
        _pendingRequestId = 0;
        if (nextId is not null && _heldSlotGear != targetGear)
        {
            _pendingRequestId = actions.Hold(nextId);
            _heldSlotGear = targetGear;
        }

        _activeDirection = direction;
        _remainingSteps = 1;
        _stepOriginGear = currentGear;
        ExpectedGear = targetGear;
        IsPending = true;
        PendingUntil = now + settings.ConfirmTimeout;
        LastShiftTime = now;
        if (direction == ShiftDecisionKind.Up)
        {
            LastUpshiftTime = now;
        }
    }

    private void EmitNextSequentialStep(int currentGear, double now, TcuSettings settings, IActionSink actions)
    {
        var pulseMs = Math.Clamp(settings.PulseMs, 20, 120);
        var delta = _activeDirection == ShiftDecisionKind.Up ? 1 : -1;

        _stepOriginGear = currentGear;
        ExpectedGear = currentGear + delta;
        IsPending = true;
        PendingUntil = now + settings.ConfirmTimeout;
        LastShiftTime = now;
        if (_activeDirection == ShiftDecisionKind.Up)
        {
            LastUpshiftTime = now;
        }

        _pendingRequestId = actions.Pulse(_activeDirection == ShiftDecisionKind.Up ? ActionShiftUp : ActionShiftDown, pulseMs);
    }
}
