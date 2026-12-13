using System.Text.Json;
using System.Text.Json.Nodes;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.App.Services;

public sealed class ModuleUiContext : IModuleUiContext
{
    private readonly DiagnosticsHub _diagnostics;
    private readonly Func<SessionInfo?> _sessionProvider;
    private readonly Func<AppSettings> _appSettingsProvider;
    private readonly Action<string, JsonObject> _saveGlobalSection;
    private readonly ProfileManager _profileManager;
    private readonly LayeredSettingsView _layeredView;

    public ModuleUiContext(
        DiagnosticsHub diagnostics,
        Func<SessionInfo?> sessionProvider,
        Func<AppSettings> appSettingsProvider,
        Action<string, JsonObject> saveGlobalSection,
        ProfileManager profileManager,
        LayeredSettingsView layeredView)
    {
        _diagnostics = diagnostics;
        _sessionProvider = sessionProvider;
        _appSettingsProvider = appSettingsProvider;
        _saveGlobalSection = saveGlobalSection;
        _profileManager = profileManager;
        _layeredView = layeredView;
    }

    public DiagnosticsHub Diagnostics => _diagnostics;
    public SessionInfo? CurrentSession => _sessionProvider();

    public T GetSettings<T>(string section, SettingsScope scope = SettingsScope.CurrentCar) where T : class, new()
    {
        if (scope == SettingsScope.CurrentCar)
        {
            return _layeredView.Get<T>(section);
        }

        var defaultsObj = SettingsLayering.ToJsonObject(new T());
        var globalSection = _appSettingsProvider().Modules[section] as JsonObject;
        var merged = SettingsLayering.DeepMerge(defaultsObj, globalSection);
        return merged.Deserialize<T>(JsonConfigStore.DefaultOptions) ?? new T();
    }

    public void SaveSettings<T>(string section, T value, SettingsScope scope = SettingsScope.Global) where T : class
    {
        var node = SettingsLayering.ToJsonObject(value);
        if (scope == SettingsScope.Global)
        {
            _saveGlobalSection(section, node);
        }
        else
        {
            _profileManager.SetCarSection(section, node);
        }

        _layeredView.Invalidate();
    }
}
