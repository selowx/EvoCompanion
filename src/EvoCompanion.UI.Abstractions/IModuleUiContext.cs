using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.UI.Abstractions;

public interface IModuleUiContext
{
    DiagnosticsHub Diagnostics { get; }
    SessionInfo? CurrentSession { get; }
    T GetSettings<T>(string section, SettingsScope scope = SettingsScope.CurrentCar) where T : class, new();
    void SaveSettings<T>(string section, T value, SettingsScope scope = SettingsScope.Global) where T : class;
}
