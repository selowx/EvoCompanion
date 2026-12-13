namespace EvoCompanion.Telemetry.AcEvo.Interop;

public static class AcEvoConstants
{
    public const string PhysicsMapName = @"Local\acevo_pmf_physics";
    public const string GraphicsMapName = @"Local\acevo_pmf_graphics";
    public const string StaticMapName = @"Local\acevo_pmf_static";

    public const int AcOff = 0;
    public const int AcReplay = 1;
    public const int AcLive = 2;
    public const int AcPause = 3;

    // Documented sizes from docs/acevo/acevo_shared_memory_wrapper.hpp (#pragma pack(4))
    public const int ExpectedTyreStateSize = 256;
    public const int ExpectedDamageStateSize = 128;
    public const int ExpectedPitInfoSize = 64;
    public const int ExpectedElectronicsSize = 128;
    public const int ExpectedInstrumentationSize = 128;
    public const int ExpectedSessionStateSize = 256;
    public const int ExpectedTimingStateSize = 256;
    public const int ExpectedAssistsStateSize = 64;

    public const int ExpectedPhysicsSize = 800;
    public const int ExpectedStaticSize = 208;
    // VERIFY: confirm exact SPageFileGraphicEvo buffer size against live AC EVO build with Probe
    public const int ExpectedGraphicsSize = 4900;

    public static unsafe string ReadFixedAscii(byte* ptr, int maxLength)
    {
        var len = 0;
        while (len < maxLength && ptr[len] != 0)
        {
            len++;
        }

        if (len == 0)
        {
            return string.Empty;
        }

        return System.Text.Encoding.UTF8.GetString(ptr, len);
    }
}
