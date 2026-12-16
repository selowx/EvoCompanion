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

    // Auto-drift detection thresholds (body slip angle + counter-steer + transition linger)
    private const float AutoDriftMinSpeedKmh = 15.0f;
    private const float AutoDriftCounterSteerSlipDeg = 11.0f;
    private const float AutoDriftHighAngleSlipDeg = 16.0f;
    private const float AutoDriftExitSlipDeg = 7.0f;
    private const float CounterSteerMinLatG = 0.20f;
    private const float CounterSteerMinSteerNorm = 0.08f;
    private const double AutoDriftCounterSteerEnterSec = 0.18;
    private const double AutoDriftHighAngleEnterSec = 0.22;
    private const double AutoDriftExitLingerSec = 0.75;

    private bool _slipActive;
    private double _calmDuration;
    private double _badRatioDuration;
    private int _badRatioGear;

    private bool _autoDriftActive;
    private double _autoDriftEnterDuration;
    private double _autoDriftExitDuration;

    public bool IsSlipActive => _slipActive;
    public bool IsAutoDriftActive => _autoDriftActive;
    public bool IsDriftHold { get; private set; }
    public int? SuspectedBadRatioGear { get; private set; }

    public bool Update(
        in TelemetryFrame frame,
        in ConditionedSignals signals,
        GearRatioLearner learner,
        TcuSettings settings,
        double dt)
    {
        var safeDt = Math.Max(0.0, dt);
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

            _badRatioDuration += safeDt;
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
                _calmDuration += safeDt;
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

        UpdateAutoDrift(in frame, settings, safeDt);

        var manualDriftHold = settings.DriftMode && _slipActive && Math.Abs(frame.LatG) > 0.5f;
        IsDriftHold = _autoDriftActive || manualDriftHold;
        return _slipActive;
    }

    public static bool IsRearLocking(in TelemetryFrame frame, TcuSettings settings)
    {
        return frame.Brake >= 0.10f && MaxWheelSlip(frame.WheelSlip) > settings.SlipThreshold;
    }

    public void Reset()
    {
        _slipActive = false;
        _autoDriftActive = false;
        IsDriftHold = false;
        _calmDuration = 0.0;
        _badRatioDuration = 0.0;
        _badRatioGear = 0;
        _autoDriftEnterDuration = 0.0;
        _autoDriftExitDuration = 0.0;
        SuspectedBadRatioGear = null;
    }

    private void UpdateAutoDrift(in TelemetryFrame frame, TcuSettings settings, double dt)
    {
        if (!settings.AutoDriftDetectionEnabled ||
            frame.Status != GameStatus.Live ||
            !frame.IsFresh ||
            frame.Gear < 1 ||
            frame.SpeedKmh < AutoDriftMinSpeedKmh ||
            frame.BodySlipDeg is not { } slipDeg ||
            !float.IsFinite(slipDeg))
        {
            _autoDriftActive = false;
            _autoDriftEnterDuration = 0.0;
            _autoDriftExitDuration = 0.0;
            return;
        }

        var absSlip = MathF.Abs(slipDeg);
        var absLatG = MathF.Abs(frame.LatG);
        var absSteer = MathF.Abs(frame.SteerNormalized);

        // Counter-steer: steering wheel turned opposite to lateral acceleration direction
        // (both SteerNormalized and LatG are + = right).
        var counterSteering = absLatG >= CounterSteerMinLatG &&
                              absSteer >= CounterSteerMinSteerNorm &&
                              (frame.SteerNormalized * frame.LatG) < 0f;

        var counterSteerDrift = absSlip >= AutoDriftCounterSteerSlipDeg && counterSteering;
        var highAngleDrift = absSlip >= AutoDriftHighAngleSlipDeg &&
                             (frame.Throttle >= 0.25f || _slipActive || absLatG >= 0.35f);

        if (!_autoDriftActive)
        {
            if (counterSteerDrift || highAngleDrift)
            {
                _autoDriftEnterDuration += dt;
                var requiredEnter = counterSteerDrift ? AutoDriftCounterSteerEnterSec : AutoDriftHighAngleEnterSec;
                if (_autoDriftEnterDuration >= requiredEnter)
                {
                    _autoDriftActive = true;
                    _autoDriftEnterDuration = 0.0;
                    _autoDriftExitDuration = 0.0;
                }
            }
            else
            {
                _autoDriftEnterDuration = Math.Max(0.0, _autoDriftEnterDuration - dt * 1.5);
            }
        }
        else
        {
            // Stay in drift hold across brief left-to-right transitions; release once straightened out.
            var straightened = absSlip < AutoDriftExitSlipDeg && !counterSteering;
            if (straightened)
            {
                _autoDriftExitDuration += dt;
                if (_autoDriftExitDuration >= AutoDriftExitLingerSec)
                {
                    _autoDriftActive = false;
                    _autoDriftExitDuration = 0.0;
                }
            }
            else
            {
                _autoDriftExitDuration = 0.0;
            }
        }
    }

    private static float MaxWheelSlip(WheelQuad<float> slip)
    {
        var front = Math.Max(Math.Abs(slip.FL), Math.Abs(slip.FR));
        var rear = Math.Max(Math.Abs(slip.RL), Math.Abs(slip.RR));
        return Math.Max(front, rear);
    }
}
