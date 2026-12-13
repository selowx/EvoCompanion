using System.Windows;

namespace EvoCompanion.App.Shell;

public sealed class ModuleTabItem
{
    public ModuleTabItem(
        string moduleId,
        string displayName,
        FrameworkElement settingsView,
        FrameworkElement diagnosticsView)
    {
        ModuleId = moduleId;
        DisplayName = displayName;
        SettingsView = settingsView;
        DiagnosticsView = diagnosticsView;
    }

    public string ModuleId { get; }
    public string DisplayName { get; }
    public FrameworkElement SettingsView { get; }
    public FrameworkElement DiagnosticsView { get; }
}
