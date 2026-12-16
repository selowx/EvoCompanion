using EvoCompanion.Core.Input;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class OverrideStateMachine
{
    public const double YieldNeutralReleaseSeconds = 0.30;
    public const double ParkedNeutralMinSeconds = 0.45;
    public const double ModeCycleGearGraceSeconds = 0.35;

    private static readonly string[] GateInputIds =
    [
        "tcu.gate_R", "tcu.gate_1", "tcu.gate_2", "tcu.gate_3",
        "tcu.gate_4", "tcu.gate_5", "tcu.gate_6", "tcu.gate_7"
    ];

    private TcuState _state = TcuState.Auto;
    private TcuState _previousActiveState = TcuState.Auto;
    private double _manualUntil = double.NegativeInfinity;
    private double _allGatesReleasedSince = double.PositiveInfinity;
    private double _paddleUpHeldSince = double.PositiveInfinity;
    private bool _paddleHoldConsumed;
    private double _lastSinglePaddleTime = double.NegativeInfinity;
    private double _lastPaddleDownTime = double.NegativeInfinity;
    private double _lastModeCycleTime = double.NegativeInfinity;
    private double _nonForwardSince = double.PositiveInfinity;
    private TcuState _stateBeforeSinglePaddle = TcuState.Auto;
    private bool _bothPaddlesConsumed;
    private int _lastObservedGear = int.MinValue;

    public TcuState State => _state;

    public double GetManualRemainingSeconds(double time)
    {
        if (_state != TcuState.ManualTemp || !double.IsFinite(_manualUntil))
        {
            return 0.0;
        }

        return Math.Max(0.0, _manualUntil - time);
    }

    public bool Update(
        double time,
        in TelemetryFrame frame,
        in ConditionedSignals signals,
        IReadOnlyList<LogicalInputEvent> inputs,
        IInputState inputState,
        TcuSettings settings,
        bool executorPendingOrRecent,
        ref TcuSelector selector,
        ref TcuMode mode,
        out bool modeChanged,
        out bool enteredSuspended,
        out bool enteredYieldH)
    {
        modeChanged = false;
        enteredSuspended = false;
        enteredYieldH = false;

        var shouldSuspend = frame.Status != GameStatus.Live ||
            !frame.IsFresh ||
            (settings.SuspendInPit && frame.InPit);

        if (shouldSuspend)
        {
            if (_state != TcuState.Suspended)
            {
                _previousActiveState = _state;
                _state = TcuState.Suspended;
                enteredSuspended = true;
            }

            _lastObservedGear = frame.Gear;
            if (frame.Gear <= 0)
            {
                if (double.IsPositiveInfinity(_nonForwardSince))
                {
                    _nonForwardSince = time;
                }
            }
            else
            {
                _nonForwardSince = double.PositiveInfinity;
            }

            return false;
        }

        if (_state == TcuState.Suspended)
        {
            _state = _previousActiveState == TcuState.Suspended ? TcuState.Auto : _previousActiveState;
            _lastObservedGear = frame.Gear;
        }

        var paddlePressed = false;
        var paddleUpPressed = false;
        var paddleDownPressed = false;
        var manualTogglePressed = false;
        var modeCyclePressed = false;

        for (var i = 0; i < inputs.Count; i++)
        {
            var ev = inputs[i];
            if (ev.Type != LogicalInputEventType.Pressed)
            {
                continue;
            }

            if (string.Equals(ev.Id, "tcu.paddle_up", StringComparison.Ordinal))
            {
                paddlePressed = true;
                paddleUpPressed = true;
            }
            else if (string.Equals(ev.Id, "tcu.paddle_down", StringComparison.Ordinal))
            {
                paddlePressed = true;
                paddleDownPressed = true;
            }
            else if (string.Equals(ev.Id, "tcu.manual_toggle", StringComparison.Ordinal))
            {
                manualTogglePressed = true;
            }
            else if (string.Equals(ev.Id, "tcu.mode_cycle", StringComparison.Ordinal))
            {
                modeCyclePressed = true;
            }
        }

        // Optional Both-Paddles Combo (Left + Right pulled together) -> cycles Comfort -> Sport -> Track
        var bothHeld = inputState.IsHeld("tcu.paddle_up") && inputState.IsHeld("tcu.paddle_down");
        var bothPressedSameTick = paddleUpPressed && paddleDownPressed;
        var bothTriggered = settings.BothPaddlesCycleMode && (bothHeld || bothPressedSameTick);
        if (bothTriggered)
        {
            if (!_bothPaddlesConsumed)
            {
                _bothPaddlesConsumed = true;
                modeCyclePressed = true;
                paddlePressed = false;
                paddleUpPressed = false;
                paddleDownPressed = false;
                _paddleHoldConsumed = true;

                // Roll back accidental ManualTemp if the first finger landed <= 0.25 s before the second
                if (_state == TcuState.ManualTemp && time - _lastSinglePaddleTime <= 0.25)
                {
                    _state = _stateBeforeSinglePaddle;
                    if (_state == TcuState.Auto)
                    {
                        _manualUntil = double.NegativeInfinity;
                    }
                }
            }
        }
        else if (!inputState.IsHeld("tcu.paddle_up") && !inputState.IsHeld("tcu.paddle_down"))
        {
            _bothPaddlesConsumed = false;
        }

        if (modeCyclePressed)
        {
            mode = mode switch
            {
                TcuMode.Comfort => TcuMode.Sport,
                TcuMode.Sport => TcuMode.Track,
                _ => TcuMode.Comfort
            };
            selector = mode switch
            {
                TcuMode.Sport => TcuSelector.S,
                TcuMode.Track => TcuSelector.T,
                _ => TcuSelector.D
            };
            modeChanged = true;
            _lastModeCycleTime = time;
        }

        if (manualTogglePressed)
        {
            if (_state == TcuState.ManualLocked)
            {
                _state = TcuState.Auto;
            }
            else if (_state is TcuState.Auto or TcuState.ManualTemp ||
                     (_state == TcuState.YieldH && settings.YieldResume == YieldResumeMode.Toggle && !IsAnyGateHeld(inputState)))
            {
                _state = _state == TcuState.YieldH ? TcuState.Auto : TcuState.ManualLocked;
            }
        }

        // H-shifter modes
        if (settings.HShifterMode == HShifterMode.AutoYield)
        {
            if (IsAnyGateHeld(inputState))
            {
                _allGatesReleasedSince = double.PositiveInfinity;
                if (_state != TcuState.YieldH)
                {
                    _state = TcuState.YieldH;
                    enteredYieldH = true;
                }
            }
            else if (_state == TcuState.YieldH)
            {
                if (double.IsPositiveInfinity(_allGatesReleasedSince))
                {
                    _allGatesReleasedSince = time;
                }

                if (settings.YieldResume == YieldResumeMode.AutoNeutral &&
                    time - _allGatesReleasedSince >= YieldNeutralReleaseSeconds)
                {
                    _state = TcuState.Auto;
                    _allGatesReleasedSince = double.PositiveInfinity;
                }
            }
        }
        else if (settings.HShifterMode == HShifterMode.Prnd)
        {
            var gateMap = settings.PrndGateMap ?? TcuSettings.CreateDefaultPrndMap();
            var matchedGate = false;
            for (var i = 0; i < GateInputIds.Length; i++)
            {
                var gateId = GateInputIds[i];
                if (inputState.IsHeld(gateId) && gateMap.TryGetValue(gateId, out var mapped))
                {
                    matchedGate = true;
                    if (selector != mapped)
                    {
                        selector = mapped;
                        ApplySelectorToModeAndState(mapped, ref mode, ref modeChanged);
                    }
                    else if (mapped == TcuSelector.M && _state != TcuState.ManualLocked)
                    {
                        _state = TcuState.ManualLocked;
                    }

                    break;
                }
            }

            if (!matchedGate && settings.PrndNeutral == PrndNeutralBehavior.Neutral)
            {
                selector = TcuSelector.N;
                if (_state == TcuState.ManualLocked)
                {
                    _state = TcuState.Auto;
                }
            }
        }

        // Detect a genuine standing start from parked Neutral (>= 0.45 s) or Reverse into 1st,
        // NOT a brief 50-150 ms mid-shift Neutral gap during a manual 2nd -> 1st downshift.
        var wasInReverse = _lastObservedGear < 0;
        var sustainedNonForward = !double.IsPositiveInfinity(_nonForwardSince) &&
                                  (time - _nonForwardSince) >= ParkedNeutralMinSeconds;
        var recentPaddleDown = (time - _lastPaddleDownTime) < ParkedNeutralMinSeconds;

        var engagedFirstFromNeutralOrReverse =
            _lastObservedGear != int.MinValue &&
            _lastObservedGear <= 0 &&
            frame.Gear == 1 &&
            (wasInReverse || sustainedNonForward) &&
            !recentPaddleDown;

        // Shifting from parked Neutral/Reverse into 1st (D) returns ManualTemp immediately to Auto
        // instead of trapping the driver in accidental Manual mode on standing starts.
        if (engagedFirstFromNeutralOrReverse && _state == TcuState.ManualTemp)
        {
            _state = TcuState.Auto;
            _manualUntil = double.NegativeInfinity;
        }

        // Paddle override (ignore paddle_up used to shift Neutral/Reverse -> 1st, or both-paddles combo)
        var isDriveSelectFromNeutral = engagedFirstFromNeutralOrReverse && paddleUpPressed;
        if (paddlePressed && !isDriveSelectFromNeutral && !_bothPaddlesConsumed)
        {
            _stateBeforeSinglePaddle = _state;
            _lastSinglePaddleTime = time;
            if (paddleDownPressed)
            {
                _lastPaddleDownTime = time;
            }

            if (_state == TcuState.Auto)
            {
                _state = TcuState.ManualTemp;
                _manualUntil = time + settings.ManualTimeoutSeconds;
            }
            else if (_state == TcuState.ManualTemp)
            {
                _manualUntil = time + settings.ManualTimeoutSeconds;
            }
        }

        // Hold Right Paddle (tcu.paddle_up) for PaddleHoldToAutoSeconds to return from Manual to Auto
        if (inputState.IsHeld("tcu.paddle_up"))
        {
            if (double.IsPositiveInfinity(_paddleUpHeldSince))
            {
                _paddleUpHeldSince = time;
                _paddleHoldConsumed = false;
            }
            else if (!_paddleHoldConsumed &&
                     settings.PaddleHoldToAutoSeconds > 0.0 &&
                     (_state is TcuState.ManualTemp or TcuState.ManualLocked) &&
                     time - _paddleUpHeldSince >= settings.PaddleHoldToAutoSeconds)
            {
                _state = TcuState.Auto;
                _manualUntil = double.NegativeInfinity;
                _paddleHoldConsumed = true;
            }
        }
        else
        {
            _paddleUpHeldSince = double.PositiveInfinity;
            _paddleHoldConsumed = false;
        }

        // Unexpected telemetry gear change (unbound paddles / keyboard)
        // Do not enter ManualTemp when simply shifting N/R -> 1st to drive off, or immediately after a
        // paddle-based mode_cycle combo where AC EVO may still have seen the physical paddle press.
        var recentModeCycle = (time - _lastModeCycleTime) <= ModeCycleGearGraceSeconds;
        if (_state == TcuState.Auto &&
            _lastObservedGear != int.MinValue &&
            frame.Gear != _lastObservedGear &&
            !engagedFirstFromNeutralOrReverse &&
            !recentModeCycle &&
            !executorPendingOrRecent)
        {
            _state = TcuState.ManualTemp;
            _manualUntil = time + settings.ManualTimeoutSeconds;
        }

        // ManualTemp expiry -> back to Auto only when in a forward gear and not cornering/braking
        // (keeps TCU yielded while parked in Neutral or backing up in Reverse)
        if (_state == TcuState.ManualTemp &&
            frame.Gear >= 1 &&
            time >= _manualUntil &&
            !signals.Cornering &&
            !signals.Braking)
        {
            _state = TcuState.Auto;
        }

        _lastObservedGear = frame.Gear;
        if (frame.Gear <= 0)
        {
            if (double.IsPositiveInfinity(_nonForwardSince))
            {
                _nonForwardSince = time;
            }
        }
        else
        {
            _nonForwardSince = double.PositiveInfinity;
        }

        return _state == TcuState.Auto;
    }

    public void Reset()
    {
        _state = TcuState.Auto;
        _previousActiveState = TcuState.Auto;
        _manualUntil = double.NegativeInfinity;
        _allGatesReleasedSince = double.PositiveInfinity;
        _paddleUpHeldSince = double.PositiveInfinity;
        _paddleHoldConsumed = false;
        _lastSinglePaddleTime = double.NegativeInfinity;
        _lastPaddleDownTime = double.NegativeInfinity;
        _lastModeCycleTime = double.NegativeInfinity;
        _nonForwardSince = double.PositiveInfinity;
        _stateBeforeSinglePaddle = TcuState.Auto;
        _bothPaddlesConsumed = false;
        _lastObservedGear = int.MinValue;
    }

    private void ApplySelectorToModeAndState(TcuSelector selector, ref TcuMode mode, ref bool modeChanged)
    {
        switch (selector)
        {
            case TcuSelector.D:
                if (mode != TcuMode.Comfort) { mode = TcuMode.Comfort; modeChanged = true; }
                if (_state == TcuState.ManualLocked) _state = TcuState.Auto;
                break;
            case TcuSelector.S:
                if (mode != TcuMode.Sport) { mode = TcuMode.Sport; modeChanged = true; }
                if (_state == TcuState.ManualLocked) _state = TcuState.Auto;
                break;
            case TcuSelector.T:
                if (mode != TcuMode.Track) { mode = TcuMode.Track; modeChanged = true; }
                if (_state == TcuState.ManualLocked) _state = TcuState.Auto;
                break;
            case TcuSelector.M:
                _state = TcuState.ManualLocked;
                break;
            default:
                if (_state == TcuState.ManualLocked) _state = TcuState.Auto;
                break;
        }
    }

    private static bool IsAnyGateHeld(IInputState inputState)
    {
        for (var i = 0; i < GateInputIds.Length; i++)
        {
            if (inputState.IsHeld(GateInputIds[i]))
            {
                return true;
            }
        }

        return false;
    }
}
