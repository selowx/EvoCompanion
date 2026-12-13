namespace EvoCompanion.Modules.Blinker.Logic;

public readonly record struct SteeringReading(
    bool Available,
    float AngleDeg,
    float EffectiveLockDeg,
    float ArmThresholdDeg,
    float ReturnThresholdDeg,
    string UnavailableReason);
