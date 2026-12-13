namespace EvoCompanion.Modules.Tcu.Logic;

public sealed record TcuSettings
{
    public TcuMode Mode { get; init; } = TcuMode.Comfort;
    public TcuModeProfile Comfort { get; init; } = TcuModeProfile.CreateComfort();
    public TcuModeProfile Sport { get; init; } = TcuModeProfile.CreateSport();
    public TcuModeProfile Track { get; init; } = TcuModeProfile.CreateTrack();

    // Global hysteresis & safety limits (TCU.md §4)
    public float HUp { get; init; } = 0.06f;
    public float HDn { get; init; } = 0.06f;
    public float ROverRev { get; init; } = 0.95f;
    public float RLimiter { get; init; } = 0.985f;
    public double CooldownBrake { get; init; } = 0.25;
    public float VStopKmh { get; init; } = 8.0f;

    // Executor timing (TCU.md §9)
    public int PulseMs { get; init; } = 40;
    public double ConfirmTimeout { get; init; } = 0.5;
    public double InterPulse { get; init; } = 0.06;

    // Learner & slip (TCU.md §2, §6)
    public float FallbackRatioStep { get; init; } = 0.78f;
    public float SlipThreshold { get; init; } = 0.15f; // VERIFY: wheel-slip units in M6 FIELD_VERIFICATION.md
    public bool DriftMode { get; init; }

    // Per-car persisted learned ratios (gear -> K_g in rpm / kmh)
    public Dictionary<int, float> LearnedRatios { get; init; } = new();

    public TcuModeProfile GetProfile(TcuMode mode) => mode switch
    {
        TcuMode.Sport => Sport ?? TcuModeProfile.CreateSport(),
        TcuMode.Track => Track ?? TcuModeProfile.CreateTrack(),
        _ => Comfort ?? TcuModeProfile.CreateComfort()
    };
}
