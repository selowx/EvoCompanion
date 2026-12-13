using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Blinker.Logic;

public sealed class BlinkerStateMachine
{
    private double _tOn;
    private double? _armSince;
    private double _cancelEmitTime;
    private double _lastEmitTime = double.NegativeInfinity;
    private double _cooldownUntil;
    private int _retries;
    private int _emitsThisActivation;
    private BlinkerDirection _exhaustedDirection = BlinkerDirection.None;

    public BlinkerState State { get; private set; } = BlinkerState.Off;
    public BlinkerDirection Direction { get; private set; } = BlinkerDirection.None;
    public double? LastEmitTime => double.IsNegativeInfinity(_lastEmitTime) ? null : _lastEmitTime;
    public int EmitCount { get; private set; }

    public BlinkerStepResult Step(
        double now,
        TelemetryFrame frame,
        SteeringReading steer,
        IndicatorState tracked,
        ResolvedTrackingSource trackingSource,
        BlinkerSettings settings)
    {
        if (frame.Status != GameStatus.Live || !frame.IsFresh || !steer.Available)
        {
            State = BlinkerState.Inactive;
            Direction = BlinkerDirection.None;
            _armSince = null;
            _retries = 0;
            _emitsThisActivation = 0;
            return default;
        }

        if (State == BlinkerState.Inactive)
        {
            State = BlinkerState.Off;
            Direction = BlinkerDirection.None;
            _armSince = null;
            _retries = 0;
            _emitsThisActivation = 0;
        }

        var trackedDir = ToDirection(tracked);
        if (_exhaustedDirection != BlinkerDirection.None && trackedDir != _exhaustedDirection)
        {
            _exhaustedDirection = BlinkerDirection.None;
        }

        if (tracked == IndicatorState.Hazard)
        {
            State = BlinkerState.Hazard;
            Direction = BlinkerDirection.None;
            _armSince = null;
            _retries = 0;
            _emitsThisActivation = 0;
            _exhaustedDirection = BlinkerDirection.None;
            return default;
        }

        if (State == BlinkerState.Hazard)
        {
            State = BlinkerState.Off;
            Direction = BlinkerDirection.None;
            _armSince = null;
            _retries = 0;
            _emitsThisActivation = 0;
        }

        if (State == BlinkerState.Cooldown)
        {
            if (now < _cooldownUntil)
            {
                return default;
            }

            State = BlinkerState.Off;
            Direction = BlinkerDirection.None;
            _armSince = null;
            _retries = 0;
            _emitsThisActivation = 0;
        }

        if (State == BlinkerState.Off)
        {
            if (trackedDir != BlinkerDirection.None && trackedDir != _exhaustedDirection)
            {
                EnterPending(trackedDir, now);
            }
            else
            {
                return default;
            }
        }

        if (State == BlinkerState.Pending)
        {
            if (tracked == IndicatorState.Off)
            {
                ResetToOff();
                return default;
            }

            if (trackedDir != Direction)
            {
                EnterPending(trackedDir, now);
                return default;
            }

            var s = SteeringAngleProvider.SignedProgress(steer.AngleDeg, Direction);
            if (s >= steer.ArmThresholdDeg)
            {
                _armSince ??= now;
                if (now - _armSince.Value >= settings.ArmDwell)
                {
                    State = BlinkerState.Armed;
                    _armSince = null;
                    return default;
                }
            }
            else
            {
                _armSince = null;
            }

            if (settings.ComfortEnabled &&
                frame.SpeedKmh >= settings.ComfortMinSpeed &&
                now - _tOn >= settings.ComfortDuration)
            {
                return TryEmitCancel(now, Direction, trackingSource, settings);
            }

            return default;
        }

        if (State == BlinkerState.Armed)
        {
            if (tracked == IndicatorState.Off)
            {
                ResetToOff();
                return default;
            }

            if (trackedDir != Direction)
            {
                EnterPending(trackedDir, now);
                return default;
            }

            var s = SteeringAngleProvider.SignedProgress(steer.AngleDeg, Direction);
            if (s <= steer.ReturnThresholdDeg)
            {
                return TryEmitCancel(now, Direction, trackingSource, settings);
            }

            return default;
        }

        if (State == BlinkerState.Cancelling)
        {
            if (trackingSource == ResolvedTrackingSource.Shadow)
            {
                EnterCooldown(_cancelEmitTime + settings.Cooldown);
                return default;
            }

            if (tracked == IndicatorState.Off)
            {
                EnterCooldown(now + settings.Cooldown);
                return default;
            }

            if (trackedDir != Direction)
            {
                EnterPending(trackedDir, now);
                return default;
            }

            if (now - _cancelEmitTime >= settings.ConfirmTimeout)
            {
                if (_retries < 1 && frame.IsFresh)
                {
                    if (now - _lastEmitTime < settings.Cooldown)
                    {
                        return default;
                    }

                    if (_emitsThisActivation >= 2)
                    {
                        var dir = Direction;
                        ResetToOff();
                        _exhaustedDirection = dir;
                        return new BlinkerStepResult(BlinkerDirection.None, WarnUnconfirmed: true);
                    }

                    _retries++;
                    _cancelEmitTime = now;
                    _lastEmitTime = now;
                    EmitCount++;
                    _emitsThisActivation++;
                    return new BlinkerStepResult(Direction, WarnUnconfirmed: false);
                }

                var failedDir = Direction;
                ResetToOff();
                _exhaustedDirection = failedDir;
                return new BlinkerStepResult(BlinkerDirection.None, WarnUnconfirmed: true);
            }

            return default;
        }

        return default;
    }

    public void Reset()
    {
        State = BlinkerState.Off;
        Direction = BlinkerDirection.None;
        _tOn = 0.0;
        _armSince = null;
        _cancelEmitTime = 0.0;
        _lastEmitTime = double.NegativeInfinity;
        _cooldownUntil = 0.0;
        _retries = 0;
        _emitsThisActivation = 0;
        _exhaustedDirection = BlinkerDirection.None;
        EmitCount = 0;
    }

    private void EnterPending(BlinkerDirection dir, double now)
    {
        State = BlinkerState.Pending;
        Direction = dir;
        _tOn = now;
        _armSince = null;
        _retries = 0;
        _emitsThisActivation = 0;
    }

    private void EnterCooldown(double until)
    {
        State = BlinkerState.Cooldown;
        Direction = BlinkerDirection.None;
        _armSince = null;
        _retries = 0;
        _emitsThisActivation = 0;
        _cooldownUntil = until;
    }

    private void ResetToOff()
    {
        State = BlinkerState.Off;
        Direction = BlinkerDirection.None;
        _armSince = null;
        _retries = 0;
        _emitsThisActivation = 0;
    }

    private BlinkerStepResult TryEmitCancel(
        double now,
        BlinkerDirection dir,
        ResolvedTrackingSource trackingSource,
        BlinkerSettings settings)
    {
        if (dir == BlinkerDirection.None)
        {
            return default;
        }

        if (now - _lastEmitTime < settings.Cooldown)
        {
            return default;
        }

        var maxEmits = trackingSource == ResolvedTrackingSource.Shadow ? 1 : 2;
        if (_emitsThisActivation >= maxEmits)
        {
            return default;
        }

        State = BlinkerState.Cancelling;
        _cancelEmitTime = now;
        _lastEmitTime = now;
        _armSince = null;
        _retries = 0;
        EmitCount++;
        _emitsThisActivation++;
        return new BlinkerStepResult(dir, WarnUnconfirmed: false);
    }

    private static BlinkerDirection ToDirection(IndicatorState state)
    {
        return state switch
        {
            IndicatorState.Left => BlinkerDirection.Left,
            IndicatorState.Right => BlinkerDirection.Right,
            _ => BlinkerDirection.None
        };
    }
}
