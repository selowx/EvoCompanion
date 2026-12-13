namespace EvoCompanion.Core.Telemetry;

public sealed record SessionInfo(
    string CarId,
    string CarDisplayName,
    string TrackId,
    float StaticMaxRpm,
    int? MaxGear,
    float? SteerLockDeg);
