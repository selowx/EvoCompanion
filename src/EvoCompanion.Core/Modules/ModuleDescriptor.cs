namespace EvoCompanion.Core.Modules;

public sealed record ModuleDescriptor(
    string Id,
    string DisplayName,
    Version Version,
    string Description);
