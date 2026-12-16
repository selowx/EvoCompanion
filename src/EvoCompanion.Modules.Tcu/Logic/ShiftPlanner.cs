namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class ShiftPlanner
{
    private const double LimiterHoldSeconds = 0.15;
    private const double NativeLimiterHoldSeconds = 0.05;
    private const double WheelspinLimiterHoldSeconds = 0.35;
    private const float WheelspinFirstGearMinProjUp = 0.28f;
    private const float WheelspinHighGearMinREff = 0.70f;
    private const float WheelspinHighGearMinProjUp = 0.42f;
    private const double ManualLimiterHoldSeconds = 0.10;
    private const double ManualAntiLugHoldSeconds = 0.35;
    private const float ManualLimiterRatioThreshold = 0.975f;
    private const float ManualAntiLugRatioFloor = 0.17f;
    private const float ManualAntiLugMinRpm = 1150f;
    private const float LaunchGearHUpCap = 0.025f;
    private const float CruiseMinProjectedRpmRatio = 0.19f;
    private const double LimiterMinCooldown = 0.20;
    private const double LowSpeedMinCooldown = 0.20;
    private const double KickdownMinCooldown = 0.15;
    private const float BrakingMinDecelLongG = -0.15f;
    private const float LightBrakingMaxCap = 0.40f;
    private const float LightBrakingScale = 0.72f;
    private const float LightBrakingMaxPedal = 0.35f;
    private const float StandingStartMaxSpeedKmh = 3.0f;
    private const float SafetyMinBrake = 0.20f;
    private const float GradeDeadband = 0.035f;

    private double _limiterDwell;
    private double _brakeDwell;
    private double _upDwell;
    private double _downDwell;
    private double _manualLimiterDwell;
    private double _manualLugDwell;

    public float LastR { get; private set; }
    public float LastREff { get; private set; }
    public float LastUpThreshold { get; private set; }
    public float LastDownThreshold { get; private set; }
    public float LastProjUp { get; private set; }
    public float LastProjDown { get; private set; }
    public bool UnsafeReverseRequested { get; private set; }

    public ShiftDecision Evaluate(in PlannerInput input)
    {
        UnsafeReverseRequested = false;

        var frame = input.Frame;
        var g = frame.Gear;
        var maxRpm = frame.MaxRpm;
        var r = maxRpm > 1f ? frame.Rpm / maxRpm : 0f;

        var rEff = r;
        if (input.SlipActive && g >= 1 && input.Learner.TryGetValidRatio(g, out var kG) && maxRpm > 1f)
        {
            rEff = (kG * frame.SpeedKmh) / maxRpm;
        }

        var load = input.Signals.Load;
        var uL = input.Curves.EvaluateUp(load);
        var dL = input.Curves.EvaluateDown(load);

        // Road-grade shift bias (uphill lug prevention + downhill coast engine braking),
        // compensated for suspension squat/dive during acceleration/braking.
        if (input.Settings.GradeCompensationEnabled && frame.PitchRad is { } pitchRad && float.IsFinite(pitchRad))
        {
            var rawGrade = Math.Clamp(MathF.Sin(pitchRad), -0.25f, 0.25f);
            var squatComp = Math.Clamp(frame.LongG * 0.025f, -0.04f, 0.04f);
            var grade = rawGrade - squatComp;

            if (grade > GradeDeadband)
            {
                var bias = Math.Clamp((grade - GradeDeadband) * 0.55f, 0f, 0.08f);
                uL = Math.Min(uL + bias, input.Settings.ROverRev);
                dL = Math.Min(dL + bias, Math.Max(0.05f, uL - ShiftCurves.MinGap));
            }
            else if (grade < -GradeDeadband && frame.Throttle < 0.08f)
            {
                var bias = Math.Clamp((-grade - GradeDeadband) * 0.65f, 0f, 0.10f);
                uL = Math.Min(uL + bias, input.Settings.ROverRev);
                dL = Math.Min(dL + bias, Math.Max(0.05f, uL - ShiftCurves.MinGap));
            }
        }

        // Sustained highway cruise bias (Comfort / light Sport, never Track or uphill)
        if (input.IsCruising)
        {
            var cruiseBias = CruiseDetector.GetUpshiftBias(input.EffectiveMode, true);
            if (cruiseBias < 0f)
            {
                uL = Math.Max(dL + ShiftCurves.MinGap * 0.5f, uL + cruiseBias);
            }
        }

        var rho = input.Settings.FallbackRatioStep;

        var rProjUp = g >= 1
            ? input.Learner.ProjectRpmRatio(g, g + 1, frame.Rpm, frame.SpeedKmh, maxRpm, rho)
            : 0f;
        var rProjDn = g > 1
            ? input.Learner.ProjectRpmRatio(g, g - 1, frame.Rpm, frame.SpeedKmh, maxRpm, rho)
            : 0f;

        LastR = r;
        LastREff = rEff;
        LastUpThreshold = uL;
        LastDownThreshold = dL;
        LastProjUp = rProjUp;
        LastProjDown = rProjDn;

        // Rule 1: Pending shift in executor -> no new decision
        if (input.ExecutorBusy)
        {
            ResetDwells();
            return ShiftDecision.None(ShiftDecisionReason.PendingShift);
        }

        var now = input.Time;
        var dt = Math.Max(0.0, input.Dt);
        var sinceLastShift = now - input.LastShiftTime;
        var sinceLastUp = now - input.LastUpshiftTime;

        // Selector & standing-start handling (TCU.md §8)
        var selectorDecision = EvaluateSelector(in input, g, sinceLastShift);
        if (selectorDecision.HasValue)
        {
            ResetDwells();
            return selectorDecision.Value;
        }

        // Rule 2: Limiter guard (overrides all holds except drift-hold)
        // Prefer exact native ECU rev-limiter flag when exposed by AC EVO, with RPM-ratio fallback.
        // During straight-line launch wheelspin (SlipActive), require longer dwell and block upshifts
        // that would bog down in the next gear (prevents 1 -> 2 -> 3 -> 2 launch bounce-back).
        var limiterThreshold = frame.Throttle >= 0.90f
            ? Math.Min(input.Settings.RLimiter, 0.96f)
            : input.Settings.RLimiter;
        var atLimiter = frame.RpmLimiterActive || r >= limiterThreshold;
        var wheelspinBogRisk = input.SlipActive && (
            g == 1
                ? rProjUp < WheelspinFirstGearMinProjUp
                : rEff < WheelspinHighGearMinREff || rProjUp < Math.Max(dL + 0.04f, WheelspinHighGearMinProjUp));
        var requiredLimiterDwell = input.SlipActive
            ? WheelspinLimiterHoldSeconds
            : frame.RpmLimiterActive
                ? NativeLimiterHoldSeconds
                : LimiterHoldSeconds;

        if (g >= 1 && g < input.MaxGear && !input.DriftHold && !wheelspinBogRisk && atLimiter)
        {
            _limiterDwell += dt;
            if (_limiterDwell >= requiredLimiterDwell && sinceLastShift >= LimiterMinCooldown)
            {
                ResetDwells();
                return new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.LimiterGuard);
            }
        }
        else if (g >= 1 && g < input.MaxGear && !input.DriftHold && !wheelspinBogRisk && r >= limiterThreshold - 0.04f)
        {
            // Hold dwell across brief rev-limiter fuel-cut dips instead of zeroing immediately
            _limiterDwell = Math.Max(0.0, _limiterDwell - dt * 0.25);
        }
        else
        {
            _limiterDwell = 0.0;
        }

        // Rule 3: Low-speed / stop -> step down to 1st, never auto-select N
        if (frame.SpeedKmh < input.Settings.VStopKmh && g > 1 && sinceLastShift >= LowSpeedMinCooldown)
        {
            ResetDwells();
            return new ShiftDecision(ShiftDecisionKind.Down, 1, ShiftDecisionReason.LowSpeedStop);
        }

        // Rule 4: Kickdown (bypasses dwell and lockDownAfterUp; inhibited on slip, capped to 1 gear mid-corner)
        if (input.KickdownSteps > 0 &&
            g > 1 &&
            !input.DriftHold &&
            !input.SlipActive &&
            sinceLastShift >= KickdownMinCooldown)
        {
            var maxAllowedSteps = input.Signals.Cornering ? 1 : input.KickdownSteps;
            var clampedSteps = Math.Min(maxAllowedSteps, g - 1);
            ResetDwells();
            return new ShiftDecision(ShiftDecisionKind.Down, clampedSteps, ShiftDecisionReason.Kickdown);
        }

        // Rule 5: Braking downshift
        var brakeCooldown = Math.Max(input.Settings.CooldownBrake, input.Profile.EffectiveCooldownBrake);
        var minBrakeDecelLongG = input.Profile.EffectiveBrakeMinDecelLongG;
        var requiredBrakeDwell = input.Profile.EffectiveDwellBrake;

        if (input.Signals.Braking &&
            frame.LongG < BrakingMinDecelLongG &&
            g > 1 &&
            !input.DriftHold)
        {
            var maxBrakeR = input.Profile.EffectiveRBrake(input.Settings.ROverRev);
            var stallGuard = r < input.Curves.EvaluateDown(0f);

            // In street modes (Comfort/Sport where minBrakeDecelLongG < -0.15 g), gentle braking
            // avoids aggressive high-RPM engine-braking downshifts until braking is firmer or RPM is low.
            // Track mode uses -0.15 g so aggressive race braking downshifts stay instant and uncapped.
            var lightBrakingOnly = frame.LongG > minBrakeDecelLongG && frame.Brake < LightBrakingMaxPedal;
            if (lightBrakingOnly && !stallGuard)
            {
                var lightCap = Math.Min(LightBrakingMaxCap, maxBrakeR * LightBrakingScale);
                maxBrakeR = Math.Min(maxBrakeR, lightCap);
            }

            if (rProjDn <= maxBrakeR)
            {
                var absOrLock = frame.AbsActive || input.RearLocking;
                if (!absOrLock || stallGuard)
                {
                    _brakeDwell += dt;
                    if ((stallGuard || _brakeDwell >= requiredBrakeDwell) &&
                        sinceLastShift >= brakeCooldown)
                    {
                        ResetDwells();
                        return new ShiftDecision(ShiftDecisionKind.Down, 1, ShiftDecisionReason.BrakingDownshift);
                    }
                }
                else
                {
                    _brakeDwell = 0.0;
                }
            }
            else
            {
                _brakeDwell = 0.0;
            }
        }
        else
        {
            _brakeDwell = 0.0;
        }

        // Rule 6: Normal upshift
        // 1st gear on 8/9-speed cars has a deeper launch ratio step (0.60..0.67); relax HUp in 1st
        // so Comfort mode shifts cleanly out of 1st instead of revving excessively at light throttle.
        var effectiveHUp = g == 1 ? Math.Min(input.Settings.HUp, LaunchGearHUpCap) : input.Settings.HUp;
        var minProjAfterUp = input.IsCruising
            ? Math.Max(dL + effectiveHUp, CruiseMinProjectedRpmRatio)
            : dL + effectiveHUp;

        var canUpshift =
            g >= 1 &&
            g < input.MaxGear &&
            rEff >= uL &&
            rProjUp >= minProjAfterUp &&
            !input.Signals.Braking &&
            input.Holds == TcuHoldFlags.None &&
            sinceLastShift >= input.Profile.CooldownUp;

        if (canUpshift)
        {
            _upDwell += dt;
            if (_upDwell >= input.Profile.EffectiveDwellUp)
            {
                ResetDwells();
                return new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.Upshift);
            }
        }
        else
        {
            _upDwell = 0.0;
        }

        // Rule 7: Normal downshift
        var downThreshold = input.Signals.Cornering ? dL - 0.05f : dL;
        var maxAllowedAfterDown = Math.Min(uL - input.Settings.HDn, input.Settings.ROverRev);
        var normalStallGuard = r < input.Curves.EvaluateDown(0f);

        var canDownshift =
            g > 1 &&
            !input.DriftHold &&
            (!input.RearLocking || normalStallGuard) &&
            r <= downThreshold &&
            rProjDn <= maxAllowedAfterDown &&
            sinceLastShift >= input.Profile.CooldownDown &&
            sinceLastUp >= input.Profile.LockDownAfterUp;

        if (canDownshift)
        {
            _downDwell += dt;
            if (_downDwell >= input.Profile.EffectiveDwellDown)
            {
                ResetDwells();
                return new ShiftDecision(ShiftDecisionKind.Down, 1, ShiftDecisionReason.Downshift);
            }
        }
        else
        {
            _downDwell = 0.0;
        }

        return ShiftDecision.None();
    }

    /// <summary>
    /// Engine protection during temporary paddle override (ManualTemp):
    /// 1) Auto-upshift on native rev limiter or >= 97.5% RPM (unless DriftMode hold is active).
    /// 2) Any-speed engine-scaled anti-lug + low-speed anti-stall downshift.
    /// Does not interrupt or reset the ManualTemp timer.
    /// </summary>
    public ShiftDecision EvaluateManualTempProtection(in PlannerInput input)
    {
        if (input.ExecutorBusy)
        {
            ResetManualDwells();
            return ShiftDecision.None(ShiftDecisionReason.PendingShift);
        }

        var frame = input.Frame;
        var g = frame.Gear;
        if (g < 1)
        {
            ResetManualDwells();
            return ShiftDecision.None();
        }

        var dt = Math.Max(0.0, input.Dt);
        var sinceLastShift = input.Time - input.LastShiftTime;
        var maxRpm = frame.MaxRpm;
        var r = maxRpm > 1f ? frame.Rpm / maxRpm : 0f;

        // 1. Redline upshift protection in ManualTemp
        if (input.Settings.ManualTempLimiterProtection &&
            g < input.MaxGear &&
            !input.DriftHold)
        {
            var atLimiter = frame.RpmLimiterActive || r >= ManualLimiterRatioThreshold;
            var requiredDwell = frame.RpmLimiterActive ? NativeLimiterHoldSeconds : ManualLimiterHoldSeconds;
            if (atLimiter)
            {
                _manualLimiterDwell += dt;
                if (_manualLimiterDwell >= requiredDwell && sinceLastShift >= LimiterMinCooldown)
                {
                    ResetManualDwells();
                    return new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.ManualLimiterGuard);
                }
            }
            else if (r >= ManualLimiterRatioThreshold - 0.035f)
            {
                _manualLimiterDwell = Math.Max(0.0, _manualLimiterDwell - dt * 0.25);
            }
            else
            {
                _manualLimiterDwell = 0.0;
            }
        }
        else
        {
            _manualLimiterDwell = 0.0;
        }

        // 2. Low-speed anti-stall and any-speed engine-scaled anti-lug downshift
        var antiLugActive = input.Settings.ManualTempAntiLugEnabled || input.Settings.ManualAntiStallEnabled;
        if (antiLugActive && g > 1 && sinceLastShift >= LowSpeedMinCooldown)
        {
            if (frame.SpeedKmh < input.Settings.VStopKmh)
            {
                ResetManualDwells();
                return new ShiftDecision(ShiftDecisionKind.Down, 1, ShiftDecisionReason.LowSpeedStop);
            }

            var minSafeR = maxRpm > 1f
                ? Math.Max(ManualAntiLugRatioFloor, ManualAntiLugMinRpm / maxRpm)
                : ManualAntiLugRatioFloor;
            var rProjDn = input.Learner.ProjectRpmRatio(
                g,
                g - 1,
                frame.Rpm,
                frame.SpeedKmh,
                maxRpm,
                input.Settings.FallbackRatioStep);

            if (r > 0.01f &&
                r < minSafeR &&
                !input.DriftHold &&
                !input.RearLocking &&
                rProjDn <= input.Settings.ROverRev)
            {
                _manualLugDwell += dt;
                if (_manualLugDwell >= ManualAntiLugHoldSeconds)
                {
                    ResetManualDwells();
                    return new ShiftDecision(ShiftDecisionKind.Down, 1, ShiftDecisionReason.AntiLug);
                }
            }
            else
            {
                _manualLugDwell = 0.0;
            }
        }
        else
        {
            _manualLugDwell = 0.0;
        }

        return ShiftDecision.None();
    }

    public ShiftDecision EvaluateManualAntiStall(in PlannerInput input)
    {
        if (input.ExecutorBusy)
        {
            return ShiftDecision.None(ShiftDecisionReason.PendingShift);
        }

        var frame = input.Frame;
        var g = frame.Gear;
        if (g <= 1)
        {
            return ShiftDecision.None();
        }

        var sinceLastShift = input.Time - input.LastShiftTime;
        if (sinceLastShift < LowSpeedMinCooldown)
        {
            return ShiftDecision.None();
        }

        var r = frame.MaxRpm > 1f ? frame.Rpm / frame.MaxRpm : 0f;
        var nearStop = frame.SpeedKmh < input.Settings.VStopKmh;
        var stallingLowSpeed = r < 0.16f && frame.SpeedKmh < 18.0f && frame.Throttle < 0.20f;

        if (nearStop || stallingLowSpeed)
        {
            return new ShiftDecision(ShiftDecisionKind.Down, 1, ShiftDecisionReason.LowSpeedStop);
        }

        return ShiftDecision.None();
    }

    public void ResetDwells()
    {
        _limiterDwell = 0.0;
        _brakeDwell = 0.0;
        _upDwell = 0.0;
        _downDwell = 0.0;
        ResetManualDwells();
    }

    public void ResetManualDwells()
    {
        _manualLimiterDwell = 0.0;
        _manualLugDwell = 0.0;
    }

    private ShiftDecision? EvaluateSelector(in PlannerInput input, int g, double sinceLastShift)
    {
        var frame = input.Frame;

        switch (input.Selector)
        {
            case TcuSelector.M:
                return ShiftDecision.None();

            case TcuSelector.R:
                if (g == -1)
                {
                    return ShiftDecision.None();
                }

                if (frame.SpeedKmh < StandingStartMaxSpeedKmh && frame.Brake >= SafetyMinBrake)
                {
                    if (sinceLastShift >= LowSpeedMinCooldown)
                    {
                        return new ShiftDecision(ShiftDecisionKind.Down, g + 1, ShiftDecisionReason.SelectorReverse);
                    }

                    return ShiftDecision.None();
                }

                UnsafeReverseRequested = true;
                return ShiftDecision.None();

            case TcuSelector.N:
                if (g == 0)
                {
                    return ShiftDecision.None();
                }

                if (sinceLastShift >= LowSpeedMinCooldown)
                {
                    if (g > 0)
                    {
                        return new ShiftDecision(ShiftDecisionKind.Down, g, ShiftDecisionReason.SelectorNeutral);
                    }

                    if (g == -1)
                    {
                        return new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.SelectorNeutral);
                    }
                }

                return ShiftDecision.None();

            default: // D, S, T
                if (g == 0)
                {
                    if (frame.SpeedKmh < StandingStartMaxSpeedKmh && sinceLastShift >= LowSpeedMinCooldown)
                    {
                        return new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.SelectorStandingStart);
                    }

                    return ShiftDecision.None();
                }

                if (g == -1)
                {
                    if (frame.SpeedKmh < StandingStartMaxSpeedKmh &&
                        frame.Brake >= SafetyMinBrake &&
                        sinceLastShift >= LowSpeedMinCooldown)
                    {
                        return new ShiftDecision(ShiftDecisionKind.Up, 2, ShiftDecisionReason.SelectorStandingStart);
                    }

                    return ShiftDecision.None();
                }

                return null; // Normal forward driving (g >= 1)
        }
    }
}
