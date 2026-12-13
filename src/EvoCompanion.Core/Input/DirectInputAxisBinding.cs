namespace EvoCompanion.Core.Input;

public sealed record DirectInputAxisBinding(
    string DeviceId,
    int Axis,
    bool Invert = false,
    float Deadzone = 0f) : InputBinding;
