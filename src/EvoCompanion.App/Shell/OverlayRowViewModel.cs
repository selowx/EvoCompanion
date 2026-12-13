using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Core.Config;

namespace EvoCompanion.App.Shell;

public sealed partial class OverlayRowViewModel : ObservableObject
{
    private readonly Action<OverlayRowViewModel> _onApply;

    public OverlayRowViewModel(
        string widgetId,
        string displayName,
        OverlayWidgetLayout layout,
        Action<OverlayRowViewModel> onApply)
    {
        WidgetId = widgetId;
        DisplayName = displayName;
        _enabled = layout.Enabled;
        _left = layout.Left;
        _top = layout.Top;
        _width = layout.Width;
        _height = layout.Height;
        _opacity = layout.Opacity;
        _scale = layout.Scale;
        _onApply = onApply;
    }

    public string WidgetId { get; }
    public string DisplayName { get; }

    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private double _left;
    [ObservableProperty] private double _top;
    [ObservableProperty] private double _width;
    [ObservableProperty] private double _height;
    [ObservableProperty] private double _opacity;
    [ObservableProperty] private double _scale;

    partial void OnEnabledChanged(bool value) => _onApply(this);

    [RelayCommand]
    private void Apply() => _onApply(this);

    public OverlayWidgetLayout ToLayout() => new()
    {
        Enabled = Enabled,
        Left = Left,
        Top = Top,
        Width = Width,
        Height = Height,
        Opacity = Opacity,
        Scale = Scale
    };
}
