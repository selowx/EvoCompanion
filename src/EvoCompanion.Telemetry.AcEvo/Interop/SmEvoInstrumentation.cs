using System.Runtime.InteropServices;

namespace EvoCompanion.Telemetry.AcEvo.Interop;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SmEvoInstrumentation
{
    public sbyte MainLightStage;
    public sbyte SpecialLightStage;
    public sbyte CockpitLightStage;
    public sbyte WiperLevel;
    public byte RainLights;
    public byte DirectionLightLeft;
    public byte DirectionLightRight;
    public byte FlashingLights;
    public byte WarningLights;
    public sbyte SelectedDisplayIndex;
    public fixed sbyte DisplayCurrentPageIndex[16];
    public byte AreHeadlightsVisible;
    public fixed byte Placeholder[101];
}
