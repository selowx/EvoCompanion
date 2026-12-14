namespace EvoCompanion.Modules.Ffb.Logic;

public enum SampleGateReason
{
    Accepted = 0,
    NotLive = 1,
    Stale = 2,
    InPit = 3,
    LowSpeed = 4,
    InvalidValue = 5,
    LowLoad = 6
}
