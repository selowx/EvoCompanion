using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class DrivingHolds
{
    private const double CorneringPostReleaseSeconds = 0.60;
    private const float LiftOffThrottleDotThreshold = -3.0f;
    private const float LiftOffPrevThrottleThreshold = 0.50f;
    private const float LiftOffEarlyReleaseThrottle = 0.30f;
    private const double LiftOffEarlyReleaseDuration = 0.30;

    private double _corneringHoldUntil = double.NegativeInfinity;
    private double _liftHoldUntil = double.NegativeInfinity;
    private double _reapplyThrottleDuration;

    public TcuHoldFlags Update(
        in TelemetryFrame frame,
        in ConditionedSignals signals,
        TcuModeProfile profile,
        bool slipActive,
        bool driftHold,
        double time,
        double dt)
    {
        var flags = TcuHoldFlags.None;

        // Cornering hold: while cornering + 0.6 s after release
        if (signals.Cornering)
        {
            _corneringHoldUntil = time + CorneringPostReleaseSeconds;
            flags |= TcuHoldFlags.Cornering;
        }
        else if (time < _corneringHoldUntil)
        {
            flags |= TcuHoldFlags.Cornering;
        }

        // Lift-off (fast-off) hold
        if (signals.ThrottleDot <= LiftOffThrottleDotThreshold &&
            signals.Throttle010Ago >= LiftOffPrevThrottleThreshold)
        {
            _liftHoldUntil = time + profile.LiftHold;
            _reapplyThrottleDuration = 0.0;
        }

        if (time < _liftHoldUntil)
        {
            if (frame.Throttle > LiftOffEarlyReleaseThrottle && !signals.Cornering)
            {
                _reapplyThrottleDuration += Math.Max(0.0, dt);
                if (_reapplyThrottleDuration >= LiftOffEarlyReleaseDuration)
                {
                    _liftHoldUntil = double.NegativeInfinity;
                    _reapplyThrottleDuration = 0.0;
                }
                else
                {
                    flags |= TcuHoldFlags.LiftOff;
                }
            }
            else
            {
                _reapplyThrottleDuration = 0.0;
                flags |= TcuHoldFlags.LiftOff;
            }
        }

        if (slipActive)
        {
            flags |= TcuHoldFlags.Slip;
        }

        if (driftHold)
        {
            flags |= TcuHoldFlags.Drift;
        }

        if (signals.Braking)
        {
            flags |= TcuHoldFlags.Braking;
        }

        return flags;
    }

    public void Reset()
    {
        _corneringHoldUntil = double.NegativeInfinity;
        _liftHoldUntil = double.NegativeInfinity;
        _reapplyThrottleDuration = 0.0;
    }
}
