namespace EvoCompanion.Core.Input;

public sealed record KeyInputBinding(ushort ScanCode, bool Extended = false) : InputBinding;
