using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Core.Config;

public sealed record AppSettings
{
    public const int MinTickHz = 30;
    public const int MaxTickHz = 240;

    public int SchemaVersion { get; init; } = 1;
    public int TickHz { get; init; } = 120;
    public TelemetrySourceKind TelemetrySource { get; init; } = TelemetrySourceKind.AcEvo;
    public string MockScenario { get; init; } = "lap";
    public string ReplayPath { get; init; } = string.Empty;
    public string[] GameExeNames { get; init; } = ["AssettoCorsaEVO"]; // Verified live in docs/acevo/FIELD_VERIFICATION.md
    public Dictionary<string, bool> EnabledModules { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, OverlayWidgetLayout> OverlayLayout { get; init; } = new(StringComparer.Ordinal);
    public JsonObject Modules { get; init; } = new();
    public bool KillSwitchEnabled { get; init; } = true;
    public bool MasterEnableOnStart { get; init; } = true;
    public bool HideOverlaysWhenGameNotRunning { get; init; } = true;
    public bool OnlyShowOverlaysWhenLive { get; init; } = true;
    public bool AutoHideBlinkerOverlayWhenOff { get; init; } = false;

    public AppSettings Sanitize(ILogger? logger = null)
    {
        var tickHz = TickHz;
        if (tickHz < MinTickHz || tickHz > MaxTickHz)
        {
            var clamped = Math.Clamp(tickHz, MinTickHz, MaxTickHz);
            logger?.LogWarning("AppSettings.TickHz {Raw} out of range [{Min}, {Max}]; clamped to {Clamped}.",
                tickHz, MinTickHz, MaxTickHz, clamped);
            tickHz = clamped;
        }

        var exeNames = GameExeNames is { Length: > 0 } ? GameExeNames : ["AssettoCorsaEVO"];
        var enabledModules = EnabledModules ?? new Dictionary<string, bool>(StringComparer.Ordinal);
        var overlayLayout = OverlayLayout ?? new Dictionary<string, OverlayWidgetLayout>(StringComparer.Ordinal);
        var modules = Modules ?? new JsonObject();

        return this with
        {
            SchemaVersion = SchemaVersion <= 0 ? 1 : SchemaVersion,
            TickHz = tickHz,
            GameExeNames = exeNames,
            EnabledModules = enabledModules,
            OverlayLayout = overlayLayout,
            Modules = modules
        };
    }
}
