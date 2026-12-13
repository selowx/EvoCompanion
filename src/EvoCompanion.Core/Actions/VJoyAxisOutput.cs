namespace EvoCompanion.Core.Actions;

public sealed record VJoyAxisOutput(uint Device, int Axis) : OutputBinding;
