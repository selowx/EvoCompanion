using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Input;

namespace EvoCompanion.Core.Config;

public sealed record BindingsFile
{
    public int SchemaVersion { get; init; } = 1;
    public Dictionary<string, List<InputBinding>> Inputs { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, OutputBinding> Actions { get; init; } = new(StringComparer.Ordinal);
}
