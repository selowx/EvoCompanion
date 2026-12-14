using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class KickdownDetector
{
    private const float FastStabThrottleDot = 2.5f;
    private const float FastStabMinThrottle = 0.70f;
    private const float FullThrottleThreshold = 0.95f;
    private const float PrevLoadThreshold = 0.80f;
    private const float RearmThrottleThreshold = 0.60f;
    private const double MinCooldownSinceLastShift = 0.15;

    private bool _armed = true;

    public bool IsArmed => _armed;

    public int Evaluate(
        in TelemetryFrame frame,
        in ConditionedSignals signals,
        TcuModeProfile profile,
        TcuSettings settings,
        GearRatioLearner learner,
        double time,
        double lastShiftTime)
    {
        if (frame.Throttle < RearmThrottleThreshold)
        {
            _armed = true;
            return 0;
        }

        if (!_armed)
        {
            return 0;
        }

        var fastStab = signals.ThrottleDot >= FastStabThrottleDot && frame.Throttle >= FastStabMinThrottle;
        var fullFloor = frame.Throttle >= FullThrottleThreshold && signals.Load010Ago < PrevLoadThreshold;

        if (!fastStab && !fullFloor)
        {
            return 0;
        }

        _armed = false;

        if (time - lastShiftTime < MinCooldownSinceLastShift)
        {
            return 0;
        }

        var g = frame.Gear;
        if (g <= 1 || frame.MaxRpm <= 1f)
        {
            return 0;
        }

        var overdriveBoost = learner.MaxGear >= 8 && g >= 7 ? 1 : 0;
        var maxSkip = Math.Clamp(profile.MaxSkip + overdriveBoost, 1, 4);
        var maxKickdownR = Math.Min(profile.RKickdown, settings.ROverRev);
        for (var k = maxSkip; k >= 1; k--)
        {
            var targetGear = g - k;
            if (targetGear < 1)
            {
                continue;
            }

            var rProj = learner.ProjectRpmRatio(
                g,
                targetGear,
                frame.Rpm,
                frame.SpeedKmh,
                frame.MaxRpm,
                settings.FallbackRatioStep);

            if (rProj <= maxKickdownR)
            {
                return k;
            }
        }

        // Money-shift protection: no target gear fits below rKickdown
        return 0;
    }

    public void Reset()
    {
        _armed = true;
    }
}
