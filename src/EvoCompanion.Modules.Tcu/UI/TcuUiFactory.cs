using System.Windows;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.Modules.Tcu.UI;

public sealed class TcuUiFactory : IModuleUiFactory
{
    public string ModuleId => TcuModule.ModuleId;

    public FrameworkElement CreateSettingsView(IModuleUiContext context)
    {
        var vm = new TcuViewModel(context);
        return new TcuSettingsView { DataContext = vm };
    }

    public FrameworkElement CreateDiagnosticsView(IModuleUiContext context)
    {
        var vm = new TcuViewModel(context);
        var view = new TcuDiagnosticsView();
        view.Attach(vm);
        return view;
    }

    public IReadOnlyList<OverlayWidgetDef> OverlayWidgets { get; } =
    [
        new OverlayWidgetDef(
            "tcu.gear",
            "TCU Gear & Mode",
            ctx => new GearWidget { DataContext = new TcuViewModel(ctx) },
            new Size(110, 82))
    ];
}
