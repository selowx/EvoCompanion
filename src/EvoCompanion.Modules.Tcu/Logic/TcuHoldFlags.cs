namespace EvoCompanion.Modules.Tcu.Logic;

[Flags]
public enum TcuHoldFlags
{
    None = 0,
    Cornering = 1 << 0,
    LiftOff = 1 << 1,
    Slip = 1 << 2,
    Drift = 1 << 3,
    Braking = 1 << 4
}
