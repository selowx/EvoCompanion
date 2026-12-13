namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class ShiftPlanner
{
    private const double LimiterHoldSeconds = 0.15;
    private const double LimiterMinCooldown = 0.20;
    private const double LowSpeedMinCooldown = 0.20;
    private const double KickdownMinCooldown = 0.15;
    private const float BrakingMinDecelLongG = -0.15f;
    private const float StandingStartMaxSpeedKmh = 3.0f;
    private const float SafetyMinBrake = 0.20f;

    private double _limiterDwell;
    private double _upDwell;
    private double _downDwell;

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
        // At full throttle (>= 0.90), guard slightly earlier (0.96) to prevent rev-limiter fuel-cut bounce
        // on cars whose limiter triggers slightly below reported static MaxRpm, with hysteresis against bounce dips.
        var limiterThreshold = frame.Throttle >= 0.90f
            ? Math.Min(input.Settings.RLimiter, 0.96f)
            : input.Settings.RLimiter;

        if (g >= 1 && g < input.MaxGear && !input.DriftHold && r >= limiterThreshold)
        {
            _limiterDwell += dt;
            if (_limiterDwell >= LimiterHoldSeconds && sinceLastShift >= LimiterMinCooldown)
            {
                ResetDwells();
                return new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.LimiterGuard);
            }
        }
        else if (g >= 1 && g < input.MaxGear && !input.DriftHold && r >= limiterThreshold - 0.04f)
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

        // Rule 4: Kickdown (bypasses dwell and lockDownAfterUp)
        if (input.KickdownSteps > 0 && g > 1 && !input.DriftHold && sinceLastShift >= KickdownMinCooldown)
        {
            var clampedSteps = Math.Min(input.KickdownSteps, g - 1);
            ResetDwells();
            return new ShiftDecision(ShiftDecisionKind.Down, clampedSteps, ShiftDecisionReason.Kickdown);
        }

        // Rule 5: Braking downshift
        if (input.Signals.Braking &&
            frame.LongG < BrakingMinDecelLongG &&
            g > 1 &&
            !input.DriftHold &&
            sinceLastShift >= input.Settings.CooldownBrake)
        {
            var maxBrakeR = Math.Min(input.Profile.RBrake, input.Settings.ROverRev);
            if (rProjDn <= maxBrakeR)
            {
                var absOrLock = frame.AbsActive || input.RearLocking;
                var stallGuard = r < input.Curves.EvaluateDown(0f);
                if (!absOrLock || stallGuard)
                {
                    ResetDwells();
                    return new ShiftDecision(ShiftDecisionKind.Down, 1, ShiftDecisionReason.BrakingDownshift);
                }
            }
        }

        // Rule 6: Normal upshift
        var canUpshift =
            g >= 1 &&
            g < input.MaxGear &&
            rEff >= uL &&
            rProjUp >= dL + input.Settings.HUp &&
            !input.Signals.Braking &&
            input.Holds == TcuHoldFlags.None &&
            sinceLastShift >= input.Profile.CooldownUp;

        if (canUpshift)
        {
            _upDwell += dt;
            if (_upDwell >= input.Profile.DwellUp)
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

        var canDownshift =
            g > 1 &&
            !input.DriftHold &&
            r <= downThreshold &&
            rProjDn <= maxAllowedAfterDown &&
            sinceLastShift >= input.Profile.CooldownDown &&
            sinceLastUp >= input.Profile.LockDownAfterUp;

        if (canDownshift)
        {
            _downDwell += dt;
            if (_downDwell >= input.Profile.DwellDown)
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
        _upDwell = 0.0;
        _downDwell = 0.0;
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
