using System.Windows;

namespace EvoCompanion.UI.Abstractions;

public sealed record OverlayWidgetDef(
    string Id,
    string DisplayName,
    Func<IModuleUiContext, FrameworkElement> CreateContent,
    Size DefaultSize);
