using System.Windows;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.Modules.Blinker.UI;

public sealed class BlinkerUiFactory : IModuleUiFactory
{
    public string ModuleId => BlinkerModule.ModuleId;

    public FrameworkElement CreateSettingsView(IModuleUiContext context)
    {
        var vm = new BlinkerViewModel(context);
        return new BlinkerSettingsView { DataContext = vm };
    }

    public FrameworkElement CreateDiagnosticsView(IModuleUiContext context)
    {
        var vm = new BlinkerViewModel(context);
        return new BlinkerDiagnosticsView { DataContext = vm };
    }

    public IReadOnlyList<OverlayWidgetDef> OverlayWidgets { get; } =
    [
        new OverlayWidgetDef(
            "blinker.indicator",
            "Turn Indicator Status",
            ctx => new IndicatorWidget { DataContext = new BlinkerViewModel(ctx) },
            new Size(140, 60))
    ];
}
