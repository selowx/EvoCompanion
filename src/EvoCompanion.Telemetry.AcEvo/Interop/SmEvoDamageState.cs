using System.Runtime.InteropServices;

namespace EvoCompanion.Telemetry.AcEvo.Interop;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SmEvoDamageState
{
    public float DamageFront;
    public float DamageRear;
    public float DamageLeft;
    public float DamageRight;
    public float DamageCenter;
    public float DamageSuspensionLF;
    public float DamageSuspensionRF;
    public float DamageSuspensionLR;
    public float DamageSuspensionRR;
    public fixed byte Placeholder[92];
}
