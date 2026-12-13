using System.Runtime.InteropServices;

namespace EvoCompanion.Telemetry.AcEvo.Interop;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SmEvoTyreState
{
    public float Slip;
    public byte Lock;
    public float TyrePressure;
    public float TyreTemperatureC;
    public float BrakeTemperatureC;
    public float BrakePressure;
    public float TyreTemperatureLeft;
    public float TyreTemperatureCenter;
    public float TyreTemperatureRight;
    public fixed byte TyreCompoundFront[33];
    public fixed byte TyreCompoundRear[33];
    public float TyreNormalizedPressure;
    public float TyreNormalizedTemperatureLeft;
    public float TyreNormalizedTemperatureCenter;
    public float TyreNormalizedTemperatureRight;
    public float BrakeNormalizedTemperature;
    public float TyreNormalizedTemperatureCore;
    public fixed byte Placeholder[128];
}
