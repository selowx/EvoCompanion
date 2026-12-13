using System.Windows;

namespace EvoCompanion.UI.Abstractions;

public interface IModuleUiFactory
{
    string ModuleId { get; }
    FrameworkElement CreateSettingsView(IModuleUiContext context);
    FrameworkElement CreateDiagnosticsView(IModuleUiContext context);
    IReadOnlyList<OverlayWidgetDef> OverlayWidgets { get; }
}
