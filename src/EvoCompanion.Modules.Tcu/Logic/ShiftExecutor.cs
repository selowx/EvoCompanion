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
    private double _nextPulseAt = double.NegativeInfinity;
    private double _suspendedUntil = double.NegativeInfinity;

    private int _lastFailedUpGear = int.MinValue;
    private int _consecutiveUpFails;

    public bool IsPending { get; private set; }
    public bool IsBusy => IsPending || _remainingSteps > 0;
    public int ExpectedGear { get; private set; }
    public double PendingUntil { get; private set; } = double.NegativeInfinity;
    public double LastShiftTime { get; private set; } = -100.0;
    public double LastUpshiftTime { get; private set; } = -100.0;
    public int ShiftCount { get; private set; }

    public bool IsSuspended(double now) => now < _suspendedUntil;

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

        _activeDirection = decision.Kind;
        _remainingSteps = decision.Steps;
        EmitNextStep(currentGear, now, settings, actions);
        return true;
    }

    public void Update(
        int currentGear,
        double now,
        TcuSettings settings,
        IActionSink actions,
        IDiagnosticsSink? diagnostics = null,
        Action<int>? onMaxGearLearned = null)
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
                diagnostics?.Notify(
                    NotificationLevel.Warning,
                    "TCU shift pulse was not confirmed in time; suspending auto-shifts for 2 s.");
            }

            return;
        }

        if (_remainingSteps > 0 && now >= _nextPulseAt)
        {
            EmitNextStep(currentGear, now, settings, actions);
        }
    }

    public void Abort(IActionSink actions)
    {
        IsPending = false;
        _remainingSteps = 0;
        _activeDirection = ShiftDecisionKind.None;
        _nextPulseAt = double.NegativeInfinity;
        PendingUntil = double.NegativeInfinity;
        actions.ReleaseAll();
    }

    public void Reset()
    {
        IsPending = false;
        _remainingSteps = 0;
        _activeDirection = ShiftDecisionKind.None;
        _nextPulseAt = double.NegativeInfinity;
        PendingUntil = double.NegativeInfinity;
        _suspendedUntil = double.NegativeInfinity;
        _lastFailedUpGear = int.MinValue;
        _consecutiveUpFails = 0;
        LastShiftTime = -100.0;
        LastUpshiftTime = -100.0;
        ShiftCount = 0;
    }

    private void EmitNextStep(int currentGear, double now, TcuSettings settings, IActionSink actions)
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

        actions.Pulse(_activeDirection == ShiftDecisionKind.Up ? ActionShiftUp : ActionShiftDown, pulseMs);
    }
}
