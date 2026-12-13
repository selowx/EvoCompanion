namespace EvoCompanion.Core.Actions;

public sealed record PassthroughOutput(string SourceInputId, uint Device, uint Button) : OutputBinding;
