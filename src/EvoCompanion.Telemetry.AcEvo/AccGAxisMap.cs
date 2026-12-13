namespace EvoCompanion.Telemetry.AcEvo;

// Verified live in AC EVO (docs/acevo/FIELD_VERIFICATION.md):
// accG[0] = Lateral (negative on right turn -> sign -1 for +right)
// accG[1] = Vertical (gravity-removed, ~0 at rest -> sign +1)
// accG[2] = Longitudinal (+ accelerating, - braking -> sign +1)
public sealed record AccGAxisMap(
    int LatIndex = 0,
    float LatSign = -1f,
    int LongIndex = 2,
    float LongSign = 1f,
    int VertIndex = 1,
    float VertSign = 1f);
