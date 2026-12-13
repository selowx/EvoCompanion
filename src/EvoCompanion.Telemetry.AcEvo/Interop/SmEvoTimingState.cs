using System.Runtime.InteropServices;

namespace EvoCompanion.Telemetry.AcEvo.Interop;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SmEvoTimingState
{
    public fixed byte CurrentLaptime[15];
    public fixed byte DeltaCurrent[15];
    public int DeltaCurrentP;
    public fixed byte LastLaptime[15];
    public fixed byte DeltaLast[15];
    public int DeltaLastP;
    public fixed byte BestLaptime[15];
    public fixed byte IdealLaptime[15];
    public fixed byte TotalTime[15];
    public byte IsInvalid;
    public fixed byte Placeholder[137];
}
