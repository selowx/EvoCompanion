namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class ShiftPlanner
{
    private const double LimiterHoldSeconds = 0.15;
    private const double LimiterMinCooldown = 0.20;
    private const double LowSpeedMinCooldown = 0.20;

    private double _limiterDwell;
    private double _upDwell;
    private double _downDwell;

    public float LastR { get; private set; }
    public float LastREff { get; private set; }
    public float LastUpThreshold { get; private set; }
    public float LastDownThreshold { get; private set; }
    public float LastProjUp { get; private set; }
    public float LastProjDown { get; private set; }

    public ShiftDecision Evaluate(in PlannerInput input)
    {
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

        // Rule 2: Limiter guard (overrides all holds except drift-hold)
        if (g >= 1 && g < input.MaxGear && !input.DriftHold && r >= input.Settings.RLimiter)
        {
            _limiterDwell += dt;
            if (_limiterDwell >= LimiterHoldSeconds && sinceLastShift >= LimiterMinCooldown)
            {
                ResetDwells();
                return new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.LimiterGuard);
            }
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

        // Extension point (M11): Rule 4 (Kickdown) & Rule 5 (Braking downshift) & §8 (Selector standing start/R/N)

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

    public void ResetDwells()
    {
        _limiterDwell = 0.0;
        _upDwell = 0.0;
        _downDwell = 0.0;
    }
}
