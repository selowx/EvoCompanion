namespace EvoCompanion.Core.Actions;

public readonly record struct ActionRequest(
    long RequestId,
    string ModuleId,
    string ActionId,
    ActionRequestKind Kind,
    int? PulseMs = null,
    float AxisValue = 0f);
