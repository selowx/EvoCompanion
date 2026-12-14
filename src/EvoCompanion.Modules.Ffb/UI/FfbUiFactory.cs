using System.Windows;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.Modules.Ffb.UI;

public sealed class FfbUiFactory : IModuleUiFactory
{
    public string ModuleId => FfbModule.ModuleId;

    public FrameworkElement CreateSettingsView(IModuleUiContext context)
    {
        var vm = new FfbViewModel(context);
        return new FfbSettingsView { DataContext = vm };
    }

    public FrameworkElement CreateDiagnosticsView(IModuleUiContext context)
    {
        var vm = new FfbViewModel(context);
        var view = new FfbDiagnosticsView();
        view.Attach(vm);
        return view;
    }

    public IReadOnlyList<OverlayWidgetDef> OverlayWidgets { get; } =
    [
        new OverlayWidgetDef(
            "ffb.clipbar",
            "FFB Clipping Meter",
            ctx => new ClipBarWidget { DataContext = new FfbViewModel(ctx) },
            new Size(240, 54))
    ];
}
