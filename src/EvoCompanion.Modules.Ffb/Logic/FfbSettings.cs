namespace EvoCompanion.Modules.Ffb.Logic;

public sealed record FfbSettings
{
    // Sampling & signal interpretation
    public float FfbScale { get; init; } = 1.0f;
    public bool SignalIsPostGain { get; init; } = true; // VERIFY: confirmed via M15 wizard
    public float ClipThreshold { get; init; } = 0.95f;

    // AC EVO VertG is gravity-removed (0.0 g at rest per FIELD_VERIFICATION.md)
    public float VertGBaseline { get; init; } = 0.0f;

    // Outlier filtering pipeline
    public float MinSpeedKmh { get; init; } = 20.0f;
    public bool ActiveLoadGateEnabled { get; init; } = true;
    public float MinActiveLatG { get; init; } = 0.25f;
    public float MinActiveFfb { get; init; } = 0.12f;
    public float ImpactHorizontalGThreshold { get; init; } = 3.5f;
    public float ImpactJerkThreshold { get; init; } = 40.0f;
    public float ImpactVertDeltaGThreshold { get; init; } = 2.5f;
    public float ImpactSpeedDropKmh { get; init; } = 20.0f;
    public double ImpactPreWindowSec { get; init; } = 0.5;
    public double ImpactPostWindowSec { get; init; } = 2.0;
    public double HampelWindowSec { get; init; } = 0.25;
    public float HampelSigmaFactor { get; init; } = 5.0f;
    public float HampelMinDelta { get; init; } = 0.15f;
    public double HistogramHalfLifeSec { get; init; } = 120.0;

    // Advisor & semi-auto nudger (active in M15, nudger off by default)
    public float ClipMaxFrac { get; init; } = 0.005f;
    public float P99LowTarget { get; init; } = 0.88f;
    public float P99HighTarget { get; init; } = 0.95f;
    public float P99Target { get; init; } = 0.92f;
    public double MinAcceptedSeconds { get; init; } = 60.0;
    public double EvaluateIntervalSeconds { get; init; } = 10.0;

    public bool NudgerEnabled { get; init; }
    public bool StraightLineNudgeEnabled { get; init; }
    public float StepPctPerPress { get; init; } = 1.0f;
    public float GainMinPct { get; init; } = 20.0f;
    public float GainMaxPct { get; init; } = 150.0f;
    public float MaxSessionChangePct { get; init; } = 30.0f;
    public int MaxPressesPerApply { get; init; } = 5;
    public int NudgeSpacingMs { get; init; } = 150;
    public int NudgePulseMs { get; init; } = 50;

    // Per-car profile state (§6)
    public bool AutoSyncCarFfbGain { get; init; } = true;
    public float CurrentGainPct { get; init; } = 100.0f;
    public float? RecommendedGainPct { get; init; }
    public float? LastP99 { get; init; }
    public float? LastClipFrac { get; init; }
    public string Notes { get; init; } = string.Empty;
    public string? UpdatedUtc { get; init; }

    public FfbSettings Clamp()
    {
        var gainMin = Math.Clamp(GainMinPct, 5.0f, 100.0f);
        var gainMax = Math.Clamp(GainMaxPct, Math.Max(gainMin + 5.0f, 50.0f), 300.0f);
        return this with
        {
            FfbScale = Math.Clamp(FfbScale, 0.05f, 10.0f),
            ClipThreshold = Math.Clamp(ClipThreshold, 0.50f, 1.00f),
            VertGBaseline = Math.Clamp(VertGBaseline, -2.0f, 2.0f),
            MinSpeedKmh = Math.Clamp(MinSpeedKmh, 0.0f, 150.0f),
            MinActiveLatG = Math.Clamp(MinActiveLatG, 0.0f, 2.0f),
            MinActiveFfb = Math.Clamp(MinActiveFfb, 0.0f, 0.50f),
            ImpactHorizontalGThreshold = Math.Clamp(ImpactHorizontalGThreshold, 1.0f, 15.0f),
            ImpactJerkThreshold = Math.Clamp(ImpactJerkThreshold, 5.0f, 200.0f),
            ImpactVertDeltaGThreshold = Math.Clamp(ImpactVertDeltaGThreshold, 0.5f, 10.0f),
            ImpactSpeedDropKmh = Math.Clamp(ImpactSpeedDropKmh, 5.0f, 100.0f),
            ImpactPreWindowSec = Math.Clamp(ImpactPreWindowSec, 0.0, 2.0),
            ImpactPostWindowSec = Math.Clamp(ImpactPostWindowSec, 0.1, 10.0),
            HampelWindowSec = Math.Clamp(HampelWindowSec, 0.05, 2.0),
            HampelSigmaFactor = Math.Clamp(HampelSigmaFactor, 1.0f, 15.0f),
            HampelMinDelta = Math.Clamp(HampelMinDelta, 0.01f, 0.80f),
            HistogramHalfLifeSec = Math.Clamp(HistogramHalfLifeSec, 10.0, 1200.0),
            ClipMaxFrac = Math.Clamp(ClipMaxFrac, 0.0005f, 0.10f),
            P99LowTarget = Math.Clamp(P99LowTarget, 0.50f, 0.95f),
            P99HighTarget = Math.Clamp(P99HighTarget, 0.80f, 0.99f),
            P99Target = Math.Clamp(P99Target, 0.60f, 0.97f),
            MinAcceptedSeconds = Math.Clamp(MinAcceptedSeconds, 5.0, 600.0),
            EvaluateIntervalSeconds = Math.Clamp(EvaluateIntervalSeconds, 1.0, 60.0),
            StepPctPerPress = Math.Clamp(StepPctPerPress, 0.1f, 20.0f),
            GainMinPct = gainMin,
            GainMaxPct = gainMax,
            MaxSessionChangePct = Math.Clamp(MaxSessionChangePct, 5.0f, 100.0f),
            MaxPressesPerApply = Math.Clamp(MaxPressesPerApply, 1, 20),
            NudgeSpacingMs = Math.Clamp(NudgeSpacingMs, 50, 1000),
            NudgePulseMs = Math.Clamp(NudgePulseMs, 20, 250),
            CurrentGainPct = Math.Clamp(CurrentGainPct, gainMin, gainMax)
        };
    }
}
