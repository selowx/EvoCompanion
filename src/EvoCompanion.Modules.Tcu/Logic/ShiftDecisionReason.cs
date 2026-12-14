namespace EvoCompanion.Modules.Tcu.Logic;

public enum ShiftDecisionReason
{
    None = 0,
    PendingShift = 1,
    LimiterGuard = 2,
    LowSpeedStop = 3,
    Kickdown = 4,
    BrakingDownshift = 5,
    Upshift = 6,
    Downshift = 7,
    SelectorStandingStart = 8,
    SelectorReverse = 9,
    SelectorNeutral = 10,
    AntiLug = 11,
    ManualLimiterGuard = 12
}
