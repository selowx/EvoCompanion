using System.Runtime.InteropServices;

namespace EvoCompanion.Telemetry.AcEvo.Interop;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SmEvoPitInfo
{
    public sbyte Damage;
    public sbyte Fuel;
    public sbyte TyresLF;
    public sbyte TyresRF;
    public sbyte TyresLR;
    public sbyte TyresRR;
    public fixed byte Placeholder[58];
}
