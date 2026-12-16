namespace EvoCompanion.Core.Telemetry;

public sealed record TelemetryFrame
{
    public static TelemetryFrame Empty { get; } = new();

    public long Sequence { get; init; }
    public double Timestamp { get; init; }
    public GameStatus Status { get; init; }
    public bool IsFresh { get; init; }
    public int Gear { get; init; }
    public float Rpm { get; init; }
    public float MaxRpm { get; init; }
    public float SpeedKmh { get; init; }
    public float Throttle { get; init; }
    public float Brake { get; init; }
    public float Clutch { get; init; }
    public float SteerNormalized { get; init; }
    public float? SteerDegrees { get; init; }
    public float LatG { get; init; }
    public float LongG { get; init; }
    public float VertG { get; init; }
    public WheelQuad<float> WheelSlip { get; init; }
    public bool AbsActive { get; init; }
    public bool TcActive { get; init; }
    public bool InPit { get; init; }
    public float FinalFf { get; init; }
    public IndicatorState? Indicators { get; init; }
    public string? PerformanceModeName { get; init; }
    public int? PerformanceModeIndex { get; init; }
    public int? PerformanceModeMax { get; init; }
    public bool RpmLimiterActive { get; init; }
    public bool GameAutoShifterOn { get; init; }
    public float? CarFfbMultiplier { get; init; }
    public float? PitchRad { get; init; }
    public float? BodySlipDeg { get; init; }
}
