using System.Runtime.InteropServices;

namespace EvoCompanion.Telemetry.AcEvo.Interop;

/// <summary>
/// SPageFileStaticEvo from docs/acevo/acevo_shared_memory_wrapper.hpp (#pragma pack(4)).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct AcEvoStatic
{
    public fixed byte SmVersion[15];
    public fixed byte AcEvoVersion[15];
    public int Session;
    public fixed byte SessionName[33];
    public byte EventId;
    public byte SessionId;
    public int StartingGrip;
    public float StartingAmbientTemperatureC;
    public float StartingGroundTemperatureC;
    public byte IsStaticWeather;
    public byte IsTimedRace;
    public byte IsOnline;
    public int NumberOfSessions;
    public fixed byte Nation[33];
    public float Longitude;
    public float Latitude;
    public fixed byte Track[33];
    public fixed byte TrackConfiguration[33];
    public float TrackLengthM;
}
