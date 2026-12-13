namespace EvoCompanion.Modules.Tcu.Logic;

public readonly record struct ConditionedSignals(
    float Load,
    float Load010Ago,
    float ThrottleDot,
    float Throttle010Ago,
    float RpmDot,
    bool Cornering,
    bool Braking,
    float SteerAbsDeg);
