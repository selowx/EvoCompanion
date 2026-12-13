namespace EvoCompanion.Core.Input;

public readonly record struct LogicalInputEvent(
    string Id,
    LogicalInputEventType Type,
    float Value,
    double Timestamp);
