using System.Text.Json.Nodes;

namespace EvoCompanion.Core.Config;

public sealed record CarProfile
{
    public int SchemaVersion { get; init; } = 1;
    public string CarId { get; init; } = "unknown";
    public JsonObject Modules { get; init; } = new();
}
