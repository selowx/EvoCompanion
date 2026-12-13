namespace EvoCompanion.Core.Input;

public sealed record DirectInputButtonBinding(string DeviceId, int Button) : InputBinding;
