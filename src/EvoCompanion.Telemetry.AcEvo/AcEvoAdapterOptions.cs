using EvoCompanion.Telemetry.AcEvo.Interop;

namespace EvoCompanion.Telemetry.AcEvo;

public sealed record AcEvoAdapterOptions
{
    public string PhysicsMapName { get; init; } = AcEvoConstants.PhysicsMapName;
    public string GraphicsMapName { get; init; } = AcEvoConstants.GraphicsMapName;
    public string StaticMapName { get; init; } = AcEvoConstants.StaticMapName;
    public string[] GameExeNames { get; init; } = ["AssettoCorsaEVO"];
    public double PollHz { get; init; } = 333.0;
    public double FreshnessTimeoutSeconds { get; init; } = 0.250;

    // Verified live against AC EVO (see docs/acevo/FIELD_VERIFICATION.md)
    public float SteerSign { get; init; } = 1f;
    public bool SteerIsNormalized { get; init; } = true;
    public bool UseGraphicsSteerDegrees { get; init; } = true;
    public AccGAxisMap AccGMap { get; init; } = new();
    public float FfbScale { get; init; } = 1f;
    public bool IndicatorFieldsAvailable { get; init; } = true;
    // AC EVO wheelSlip[4] is unnormalized (0.1..234+); use dimensionless slipRatio[4] instead.
    public bool UseSlipRatio { get; init; } = true;
}
