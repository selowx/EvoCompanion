using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EvoCompanion.Core.Config;

namespace EvoCompanion.App.Overlay;

public sealed class OverlayWindow : Window
{
    private static readonly SolidColorBrush EditBorderBrush = new(Color.FromRgb(0xF5, 0xA6, 0x23));
    private static readonly SolidColorBrush EditTagBgBrush = new(Color.FromArgb(0xEE, 0x16, 0x1A, 0x23));
    private static readonly SolidColorBrush KillBorderBrush = new(Color.FromRgb(0xE1, 0x06, 0x00));
    private static readonly SolidColorBrush KillBadgeBgBrush = new(Color.FromArgb(0xF2, 0xE1, 0x06, 0x00));

    private readonly FrameworkElement _widgetContent;
    private readonly Border _frameBorder;
    private readonly Border _editTag;
    private readonly Border _killBadge;
    private readonly ScaleTransform _scaleTransform;
    private double _baseWidth;
    private double _baseHeight;
    private double _scale = 1.0;
    private bool _editLayout;
    private bool _killSwitchEngaged;
    private bool _snapToGrid = true;
    private double _gridSize = OverlayGridWindow.MinorGridStep;
    private bool _suppressBoundsEvent;

    public OverlayWindow(string widgetId, string displayName, FrameworkElement content, OverlayWidgetLayout layout)
    {
        WidgetId = widgetId ?? throw new ArgumentNullException(nameof(widgetId));
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(layout);

        _widgetContent = content;

        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Manual;

        _scaleTransform = new ScaleTransform(layout.Scale, layout.Scale);
        _widgetContent.LayoutTransform = _scaleTransform;

        _editTag = new Border
        {
            Height = OverlayLayout.EditTagHeight,
            Background = EditTagBgBrush,
            Padding = new Thickness(5, 0, 5, 0),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(displayName) ? widgetId : displayName,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = EditBorderBrush,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            }
        };

        _killBadge = new Border
        {
            Height = OverlayLayout.PausedBannerHeight,
            Background = KillBadgeBgBrush,
            Padding = new Thickness(6, 0, 6, 0),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = "OUTPUTS PAUSED",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            }
        };

        var dock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_editTag, Dock.Top);
        DockPanel.SetDock(_killBadge, Dock.Top);
        dock.Children.Add(_editTag);
        dock.Children.Add(_killBadge);
        dock.Children.Add(_widgetContent);

        _frameBorder = new Border
        {
            Child = dock,
            BorderThickness = new Thickness(0),
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(3)
        };

        Content = _frameBorder;

        ApplyLayout(layout);

        MouseLeftButtonDown += OnMouseLeftButtonDown;
        PreviewKeyDown += OnPreviewKeyDown;
        LocationChanged += OnBoundsChanged;
        SizeChanged += OnBoundsChanged;
    }

    public string WidgetId { get; }
    public event Action<string, double, double, double, double>? BoundsChanged;
    public event Action? EscapePressed;

    public void ApplyLayout(OverlayWidgetLayout layout)
    {
        _suppressBoundsEvent = true;
        try
        {
            _baseWidth = layout.Width;
            _baseHeight = layout.Height;
            _scale = layout.Scale;

            _widgetContent.Width = _baseWidth;
            _widgetContent.Height = _baseHeight;
            _scaleTransform.ScaleX = _scale;
            _scaleTransform.ScaleY = _scale;

            Left = layout.Left;
            Top = layout.Top;
            Opacity = layout.Opacity;

            UpdateWindowDimensions();
        }
        finally
        {
            _suppressBoundsEvent = false;
        }
    }

    public void SetEditLayout(bool editLayout, bool snapToGrid = true)
    {
        _editLayout = editLayout;
        _snapToGrid = snapToGrid;
        _editTag.Visibility = editLayout ? Visibility.Visible : Visibility.Collapsed;
        UpdateBorderVisual();
        UpdateWindowDimensions();
        Cursor = editLayout ? Cursors.SizeAll : Cursors.Arrow;
        ClickThroughHelper.Apply(this, editLayout);
    }

    public void SetKillSwitchEngaged(bool engaged)
    {
        if (_killSwitchEngaged == engaged)
        {
            return;
        }

        _killSwitchEngaged = engaged;
        _killBadge.Visibility = engaged ? Visibility.Visible : Visibility.Collapsed;
        UpdateBorderVisual();
        UpdateWindowDimensions();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ClickThroughHelper.Apply(this, _editLayout);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (_widgetContent.DataContext is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    private void UpdateBorderVisual()
    {
        if (_editLayout)
        {
            _frameBorder.BorderThickness = new Thickness(1.5);
            _frameBorder.BorderBrush = EditBorderBrush;
        }
        else if (_killSwitchEngaged)
        {
            _frameBorder.BorderThickness = new Thickness(1.5);
            _frameBorder.BorderBrush = KillBorderBrush;
        }
        else
        {
            _frameBorder.BorderThickness = new Thickness(0);
            _frameBorder.BorderBrush = Brushes.Transparent;
        }
    }

    private void UpdateWindowDimensions()
    {
        var border = (_editLayout || _killSwitchEngaged) ? 1.5 : 0.0;
        var (w, h) = OverlayLayout.ComputeScaledWindowSize(
            _baseWidth,
            _baseHeight,
            _scale,
            showPausedBanner: _killSwitchEngaged,
            showEditTag: _editLayout,
            borderThickness: border);

        _suppressBoundsEvent = true;
        try
        {
            Width = w;
            Height = h;
        }
        finally
        {
            _suppressBoundsEvent = false;
        }
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_editLayout && e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
                if (_snapToGrid && _gridSize > 0)
                {
                    var centerX = SystemParameters.PrimaryScreenWidth * 0.5;
                    var centerY = SystemParameters.PrimaryScreenHeight * 0.5;
                    var (snappedLeft, snappedTop) = OverlayLayout.SnapToGridOrCenter(
                        Left,
                        Top,
                        ActualWidth > 0 ? ActualWidth : Width,
                        ActualHeight > 0 ? ActualHeight : Height,
                        _gridSize,
                        centerX,
                        centerY);

                    _suppressBoundsEvent = true;
                    try
                    {
                        Left = snappedLeft;
                        Top = snappedTop;
                    }
                    finally
                    {
                        _suppressBoundsEvent = false;
                    }

                    BoundsChanged?.Invoke(WidgetId, Left, Top, _baseWidth, _baseHeight);
                }
            }
            catch (InvalidOperationException)
            {
                // Ignored if mouse released before DragMove started.
            }
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_editLayout)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            EscapePressed?.Invoke();
            return;
        }

        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10.0 : 1.0;
        var dx = 0.0;
        var dy = 0.0;
        switch (e.Key)
        {
            case Key.Left: dx = -step; break;
            case Key.Right: dx = step; break;
            case Key.Up: dy = -step; break;
            case Key.Down: dy = step; break;
            default: return;
        }

        e.Handled = true;
        _suppressBoundsEvent = true;
        try
        {
            Left = Math.Round(Left + dx);
            Top = Math.Round(Top + dy);
        }
        finally
        {
            _suppressBoundsEvent = false;
        }

        BoundsChanged?.Invoke(WidgetId, Left, Top, _baseWidth, _baseHeight);
    }

    private void OnBoundsChanged(object? sender, EventArgs e)
    {
        if (_suppressBoundsEvent || !_editLayout)
        {
            return;
        }

        BoundsChanged?.Invoke(WidgetId, Left, Top, _baseWidth, _baseHeight);
    }
}
