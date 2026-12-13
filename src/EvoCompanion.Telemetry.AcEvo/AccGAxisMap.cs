namespace EvoCompanion.Telemetry.AcEvo;

public sealed record AccGAxisMap(
    int LatIndex = 0,
    float LatSign = 1f,
    int LongIndex = 1,
    float LongSign = 1f,
    int VertIndex = 2,
    float VertSign = 1f);
