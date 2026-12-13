namespace EvoCompanion.Modules.Ffb.Logic;

public sealed record ClipMonitorSnapshot(
    float Instant,
    float PeakHold,
    float ClipFrac5s,
    float ClipFracSession,
    long TotalSamples,
    long ClippedSamples);
