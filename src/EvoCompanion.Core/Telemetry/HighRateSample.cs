namespace EvoCompanion.Core.Telemetry;

public readonly record struct HighRateSample(
    double Timestamp,
    long Sequence,
    float FinalFf,
    float LatG,
    float LongG,
    float VertG,
    float SpeedKmh,
    float Brake);
