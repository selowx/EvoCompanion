namespace EvoCompanion.Core.Actions;

public sealed record KeyOutput(ushort ScanCode, bool Extended = false) : OutputBinding;
