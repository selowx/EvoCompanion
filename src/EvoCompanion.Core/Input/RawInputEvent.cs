namespace EvoCompanion.Core.Input;

public readonly record struct RawInputEvent(
    RawInputSourceKind SourceKind,
    string DeviceId,
    int Index,
    float Value,
    double Timestamp,
    bool Extended = false);
