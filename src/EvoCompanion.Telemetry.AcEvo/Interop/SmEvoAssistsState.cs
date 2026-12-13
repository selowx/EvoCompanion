using System.Runtime.InteropServices;

namespace EvoCompanion.Telemetry.AcEvo.Interop;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SmEvoAssistsState
{
    public byte AutoGear;
    public byte AutoBlip;
    public byte AutoClutch;
    public byte AutoClutchOnStart;
    public byte ManualIgnitionEStart;
    public byte AutoPitLimiter;
    public byte StandingStartAssist;
    public float AutoSteer;
    public float ArcadeStabilityControl;
    public fixed byte Placeholder[48];
}
