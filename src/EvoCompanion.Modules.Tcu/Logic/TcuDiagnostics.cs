namespace EvoCompanion.Modules.Tcu.Logic;

public sealed record TcuDiagnostics(
    TcuState State,
    TcuMode Mode,
    TcuSelector Selector,
    int Gear,
    int ExpectedGear,
    float RpmRatio,
    float EffectiveRpmRatio,
    float Load,
    float UpThreshold,
    float DownThreshold,
    float ProjectedUp,
    float ProjectedDown,
    TcuHoldFlags ActiveHolds,
    IReadOnlyDictionary<int, (float K, bool Valid)> LearnedRatios,
    ShiftDecision LastDecision,
    int ShiftCount,
    double LastShiftTime,
    bool IsCruising = false,
    bool IsRaceCarAutoDetected = false,
    string CurrentCarName = "");
