namespace EvoCompanion.Telemetry.Mock;

public readonly record struct MockGameCommand(MockGameCommandKind Kind, int GearSlot = 0);
