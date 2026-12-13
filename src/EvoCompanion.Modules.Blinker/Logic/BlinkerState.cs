namespace EvoCompanion.Modules.Blinker.Logic;

public enum BlinkerState
{
    Off = 0,
    Pending = 1,
    Armed = 2,
    Cancelling = 3,
    Hazard = 4,
    Cooldown = 5,
    Inactive = 6
}
