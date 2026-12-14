using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Core.Config;

namespace EvoCompanion.App.Shell;

public sealed partial class OverlayRowViewModel : ObservableObject
{
    private readonly Action<OverlayRowViewModel, bool> _onApply;

    public OverlayRowViewModel(
        string widgetId,
        string displayName,
        OverlayWidgetLayout layout,
        Action<OverlayRowViewModel, bool> onApply)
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

    public string OpacityDisplay => string.Create(CultureInfo.InvariantCulture, $"{Opacity * 100.0:F0}%");
    public string ScaleDisplay => string.Create(CultureInfo.InvariantCulture, $"{Scale:F2}x");

    partial void OnEnabledChanged(bool value) => _onApply(this, false);

    partial void OnOpacityChanged(double value)
    {
        OnPropertyChanged(nameof(OpacityDisplay));
        _onApply(this, false);
    }

    partial void OnScaleChanged(double value)
    {
        OnPropertyChanged(nameof(ScaleDisplay));
        _onApply(this, false);
    }

    [RelayCommand]
    private void Apply() => _onApply(this, true);

    public void SyncPositionFromDrag(double left, double top)
    {
        Left = Math.Round(left);
        Top = Math.Round(top);
    }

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
