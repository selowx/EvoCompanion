namespace EvoCompanion.Core.Actions;

public sealed record LogicalActionDef(
    string Id,
    string DisplayName,
    ActionKind Kind,
    int DefaultPulseMs = 40);
