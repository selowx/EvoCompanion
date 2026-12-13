using EvoCompanion.Telemetry.AcEvo.Interop;

namespace EvoCompanion.Telemetry.AcEvo;

public sealed record AcEvoAdapterOptions
{
    public string PhysicsMapName { get; init; } = AcEvoConstants.PhysicsMapName;
    public string GraphicsMapName { get; init; } = AcEvoConstants.GraphicsMapName;
    public string StaticMapName { get; init; } = AcEvoConstants.StaticMapName;
    public string[] GameExeNames { get; init; } = ["AssettoCorsaEVO"]; // VERIFY: confirmed AssettoCorsaEVO.exe on disk; re-verify live process name in M6
    public double PollHz { get; init; } = 333.0; // VERIFY: live physics packet rate in M6
    public double FreshnessTimeoutSeconds { get; init; } = 0.250;

    // VERIFY: confirm all signs/scales below with Probe in M6 and record in docs/acevo/FIELD_VERIFICATION.md
    public float SteerSign { get; init; } = 1f;
    public bool SteerIsNormalized { get; init; } = true;
    public bool UseGraphicsSteerDegrees { get; init; } = true;
    public AccGAxisMap AccGMap { get; init; } = new();
    public float FfbScale { get; init; } = 1f;
    public bool IndicatorFieldsAvailable { get; init; } = true;
}
