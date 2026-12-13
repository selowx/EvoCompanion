using System.Runtime.InteropServices;

namespace EvoCompanion.Telemetry.AcEvo.Interop;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SmEvoSessionState
{
    public fixed byte PhaseName[33];
    public fixed byte TimeLeft[15];
    public int TimeLeftMs;
    public fixed byte WaitTime[15];
    public int TotalLap;
    public int CurrentLap;
    public int LightsOn;
    public int LightsMode;
    public float LapLengthKm;
    public int EndSessionFlag;
    public fixed byte TimeToNextSession[15];
    public byte DisconnectedFromServer;
    public byte RestartSeasonEnabled;
    public byte UiEnableDrive;
    public byte UiEnableSetup;
    public byte IsReadyToNextBlinking;
    public byte ShowWaitingForPlayers;
    public fixed byte Placeholder[140];
}
