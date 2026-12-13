using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EvoCompanion.Core.Config;

namespace EvoCompanion.App.Overlay;

public sealed class OverlayWindow : Window
{
    private static readonly SolidColorBrush EditBorderBrush = new(Color.FromRgb(0xFF, 0xB8, 0x6C));
    private static readonly SolidColorBrush KillBorderBrush = new(Color.FromRgb(0xFF, 0x55, 0x55));
    private static readonly SolidColorBrush KillBadgeBgBrush = new(Color.FromArgb(0xEE, 0xC6, 0x28, 0x28));

    private readonly Border _frameBorder;
    private readonly Border _killBadge;
    private readonly ScaleTransform _scaleTransform;
    private bool _editLayout;
    private bool _killSwitchEngaged;
    private bool _snapToGrid = true;
    private double _gridSize = OverlayGridWindow.MinorGridStep;
    private bool _suppressBoundsEvent;

    public OverlayWindow(string widgetId, FrameworkElement content, OverlayWidgetLayout layout)
    {
        WidgetId = widgetId ?? throw new ArgumentNullException(nameof(widgetId));
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(layout);

        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Manual;

        _scaleTransform = new ScaleTransform(layout.Scale, layout.Scale);
        content.LayoutTransform = _scaleTransform;

        _killBadge = new Border
        {
            Background = KillBadgeBgBrush,
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(5, 1, 5, 1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = "KILL SWITCH",
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            }
        };

        var hostGrid = new Grid();
        hostGrid.Children.Add(content);
        hostGrid.Children.Add(_killBadge);

        _frameBorder = new Border
        {
            Child = hostGrid,
            BorderThickness = new Thickness(0),
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent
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
            Left = layout.Left;
            Top = layout.Top;
            Width = layout.Width;
            Height = layout.Height;
            Opacity = layout.Opacity;
            _scaleTransform.ScaleX = layout.Scale;
            _scaleTransform.ScaleY = layout.Scale;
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
        UpdateBorderVisual();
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
    }

    private void UpdateBorderVisual()
    {
        if (_editLayout)
        {
            _frameBorder.BorderThickness = new Thickness(2);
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

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ClickThroughHelper.Apply(this, _editLayout);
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

                    BoundsChanged?.Invoke(WidgetId, Left, Top, Width, Height);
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
        if (_editLayout && e.Key == Key.Escape)
        {
            e.Handled = true;
            EscapePressed?.Invoke();
        }
    }

    private void OnBoundsChanged(object? sender, EventArgs e)
    {
        if (_suppressBoundsEvent || !_editLayout)
        {
            return;
        }

        BoundsChanged?.Invoke(WidgetId, Left, Top, Width, Height);
    }
}
