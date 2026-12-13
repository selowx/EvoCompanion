namespace EvoCompanion.Core.Actions;

public sealed record VJoyButtonOutput(uint Device, uint Button) : OutputBinding;
