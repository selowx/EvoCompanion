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

    // Executor timing & output mode (TCU.md §9)
    public TcuOutputMode OutputMode { get; init; } = TcuOutputMode.Sequential;
    public int PulseMs { get; init; } = 40;
    public double ConfirmTimeout { get; init; } = 0.5;
    public double InterPulse { get; init; } = 0.06;

    // Override & H-shifter modes (TCU.md §10, §11)
    public CarTcuPolicy CarPolicy { get; init; } = CarTcuPolicy.AutoDetect;
    public double ManualTimeoutSeconds { get; init; } = 8.0;
    public double PaddleHoldToAutoSeconds { get; init; } = 1.5;
    public bool ManualAntiStallEnabled { get; init; } = true;
    public bool ManualTempLimiterProtection { get; init; } = true;
    public bool ManualTempAntiLugEnabled { get; init; } = true;
    public bool ManualLockedAntiStallEnabled { get; init; }
    public bool SyncWithGameDriveMode { get; init; } = true;
    public bool ReverseGameDriveModeOrder { get; init; }
    public bool AdaptiveModeEnabled { get; init; }
    public double AdaptiveRelaxSeconds { get; init; } = 15.0;
    public bool CruiseDetectionEnabled { get; init; } = true;
    public bool BothPaddlesCycleMode { get; init; }
    public bool SuspendInPit { get; init; } = true;
    public HShifterMode HShifterMode { get; init; } = HShifterMode.Off;
    public YieldResumeMode YieldResume { get; init; } = YieldResumeMode.AutoNeutral;
    public PrndNeutralBehavior PrndNeutral { get; init; } = PrndNeutralBehavior.HoldLast;
    public Dictionary<string, TcuSelector> PrndGateMap { get; init; } = CreateDefaultPrndMap();
    public bool GatesBoundInGame { get; init; }

    // Experimental (off by default, disabled in UI with latency warning)
    public bool ExperimentalVirtualClutch { get; init; }
    public bool ExperimentalThrottleBlip { get; init; }

    // Learner & slip (TCU.md §2, §6)
    public float FallbackRatioStep { get; init; } = 0.78f;
    public float SlipThreshold { get; init; } = 0.15f;
    public bool AutoDriftDetectionEnabled { get; init; } = true;
    public bool DriftMode { get; init; }
    public bool GradeCompensationEnabled { get; init; } = true;

    // Per-car persisted learned ratios (gear -> K_g in rpm / kmh)
    public Dictionary<int, float> LearnedRatios { get; init; } = new();

    public TcuModeProfile GetProfile(TcuMode mode) => mode switch
    {
        TcuMode.Sport => Sport ?? TcuModeProfile.CreateSport(),
        TcuMode.Track => Track ?? TcuModeProfile.CreateTrack(),
        _ => Comfort ?? TcuModeProfile.CreateComfort()
    };

    public TcuSettings Clamp() => this with
    {
        HUp = float.IsFinite(HUp) ? Math.Clamp(HUp, 0.01f, 0.25f) : 0.06f,
        HDn = float.IsFinite(HDn) ? Math.Clamp(HDn, 0.01f, 0.25f) : 0.06f,
        ROverRev = float.IsFinite(ROverRev) ? Math.Clamp(ROverRev, 0.75f, 0.99f) : 0.95f,
        RLimiter = float.IsFinite(RLimiter) ? Math.Clamp(RLimiter, 0.85f, 1.00f) : 0.985f,
        CooldownBrake = double.IsFinite(CooldownBrake) ? Math.Clamp(CooldownBrake, 0.05, 2.0) : 0.25,
        VStopKmh = float.IsFinite(VStopKmh) ? Math.Clamp(VStopKmh, 1.0f, 30.0f) : 8.0f,
        PulseMs = Math.Clamp(PulseMs, 20, 120),
        ConfirmTimeout = double.IsFinite(ConfirmTimeout) ? Math.Clamp(ConfirmTimeout, 0.15, 2.5) : 0.5,
        InterPulse = double.IsFinite(InterPulse) ? Math.Clamp(InterPulse, 0.02, 0.5) : 0.06,
        ManualTimeoutSeconds = double.IsFinite(ManualTimeoutSeconds) ? Math.Clamp(ManualTimeoutSeconds, 1.0, 60.0) : 8.0,
        PaddleHoldToAutoSeconds = double.IsFinite(PaddleHoldToAutoSeconds) ? Math.Clamp(PaddleHoldToAutoSeconds, 0.0, 10.0) : 1.5,
        AdaptiveRelaxSeconds = double.IsFinite(AdaptiveRelaxSeconds) ? Math.Clamp(AdaptiveRelaxSeconds, 3.0, 120.0) : 15.0,
        FallbackRatioStep = float.IsFinite(FallbackRatioStep) ? Math.Clamp(FallbackRatioStep, 0.55f, 0.95f) : 0.78f,
        SlipThreshold = float.IsFinite(SlipThreshold) ? Math.Clamp(SlipThreshold, 0.03f, 0.80f) : 0.15f,
        Comfort = (Comfort ?? TcuModeProfile.CreateComfort()).WithBrakingDefaultsFor(TcuMode.Comfort),
        Sport = (Sport ?? TcuModeProfile.CreateSport()).WithBrakingDefaultsFor(TcuMode.Sport),
        Track = (Track ?? TcuModeProfile.CreateTrack()).WithBrakingDefaultsFor(TcuMode.Track),
        PrndGateMap = PrndGateMap ?? CreateDefaultPrndMap(),
        LearnedRatios = LearnedRatios ?? new Dictionary<int, float>()
    };

    public static Dictionary<string, TcuSelector> CreateDefaultPrndMap() => new(StringComparer.Ordinal)
    {
        ["tcu.gate_R"] = TcuSelector.R,
        ["tcu.gate_1"] = TcuSelector.D,
        ["tcu.gate_2"] = TcuSelector.S,
        ["tcu.gate_3"] = TcuSelector.T,
        ["tcu.gate_4"] = TcuSelector.M
    };
}
