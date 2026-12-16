using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class SlipDetector
{
    private const float RatioEnterThreshold = 0.10f;
    private const float RatioReleaseThreshold = 0.05f;
    private const float BadRatioMismatchThreshold = 0.20f;
    private const double BadRatioInvalidateSeconds = 1.50;
    private const float RpmDotSpikeThreshold = 6000f;
    private const double ReleaseHoldSeconds = 0.30;

    private bool _slipActive;
    private double _calmDuration;
    private double _badRatioDuration;
    private int _badRatioGear;

    public bool IsSlipActive => _slipActive;
    public bool IsDriftHold { get; private set; }
    public int? SuspectedBadRatioGear { get; private set; }

    public bool Update(
        in TelemetryFrame frame,
        in ConditionedSignals signals,
        GearRatioLearner learner,
        TcuSettings settings,
        double dt)
    {
        var g = frame.Gear;
        var ratioExcess = 0f;
        float kG = 0f;
        var hasValidRatio = g >= 1 && frame.SpeedKmh > 5f && learner.TryGetValidRatio(g, out kG) && kG > 0.1f;
        if (hasValidRatio)
        {
            var expectedRpm = kG * frame.SpeedKmh;
            ratioExcess = expectedRpm > 1f ? (frame.Rpm / expectedRpm) - 1.0f : 0f;
        }

        var maxWheelSlip = MaxWheelSlip(frame.WheelSlip);
        var tcSlip = frame.TcActive && frame.Throttle >= 0.25f;
        var rpmSpike = signals.RpmDot > RpmDotSpikeThreshold && frame.SpeedKmh > 10f;
        var physicalSlip = maxWheelSlip > settings.SlipThreshold || tcSlip || rpmSpike;

        // Self-healing guard: if learned ratio persistently disagrees with smooth non-slipping driving
        // (e.g. a stale/poisoned ratio or changed gearbox setup), flag the gear for invalidation so
        // SlipDetector can never permanently deadlock upshifts.
        SuspectedBadRatioGear = null;
        if (hasValidRatio &&
            !physicalSlip &&
            MathF.Abs(ratioExcess) > BadRatioMismatchThreshold &&
            frame.SpeedKmh > 15f &&
            frame.Clutch < 0.05f &&
            MathF.Abs(signals.RpmDot) < 1500f)
        {
            if (_badRatioGear != g)
            {
                _badRatioGear = g;
                _badRatioDuration = 0.0;
            }

            _badRatioDuration += Math.Max(0.0, dt);
            if (_badRatioDuration >= BadRatioInvalidateSeconds)
            {
                SuspectedBadRatioGear = g;
                _badRatioDuration = 0.0;
                _badRatioGear = 0;
            }
        }
        else
        {
            _badRatioDuration = 0.0;
            _badRatioGear = 0;
        }

        var triggered =
            (hasValidRatio && ratioExcess > RatioEnterThreshold) ||
            physicalSlip;

        if (triggered)
        {
            _slipActive = true;
            _calmDuration = 0.0;
        }
        else if (_slipActive)
        {
            var isCalm =
                (!hasValidRatio || ratioExcess < RatioReleaseThreshold) &&
                maxWheelSlip <= settings.SlipThreshold &&
                !tcSlip &&
                !rpmSpike;

            if (isCalm)
            {
                _calmDuration += Math.Max(0.0, dt);
                if (_calmDuration >= ReleaseHoldSeconds)
                {
                    _slipActive = false;
                    _calmDuration = 0.0;
                }
            }
            else
            {
                _calmDuration = 0.0;
            }
        }

        IsDriftHold = settings.DriftMode && _slipActive && Math.Abs(frame.LatG) > 0.5f;
        return _slipActive;
    }

    public static bool IsRearLocking(in TelemetryFrame frame, TcuSettings settings)
    {
        return frame.Brake >= 0.10f && MaxWheelSlip(frame.WheelSlip) > settings.SlipThreshold;
    }

    private static float MaxWheelSlip(WheelQuad<float> slip)
    {
        var front = Math.Max(Math.Abs(slip.FL), Math.Abs(slip.FR));
        var rear = Math.Max(Math.Abs(slip.RL), Math.Abs(slip.RR));
        return Math.Max(front, rear);
    }

    public void Reset()
    {
        _slipActive = false;
        IsDriftHold = false;
        _calmDuration = 0.0;
        _badRatioDuration = 0.0;
        _badRatioGear = 0;
        SuspectedBadRatioGear = null;
    }
}
