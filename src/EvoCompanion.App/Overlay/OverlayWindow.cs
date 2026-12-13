using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EvoCompanion.Core.Config;

namespace EvoCompanion.App.Overlay;

public sealed class OverlayWindow : Window
{
    private static readonly SolidColorBrush EditBorderBrush = new(Color.FromRgb(0xFF, 0xB8, 0x6C));

    private readonly Border _frameBorder;
    private readonly ScaleTransform _scaleTransform;
    private bool _editLayout;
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

        _frameBorder = new Border
        {
            Child = content,
            BorderThickness = new Thickness(0),
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent
        };

        Content = _frameBorder;

        ApplyLayout(layout);

        MouseLeftButtonDown += OnMouseLeftButtonDown;
        LocationChanged += OnBoundsChanged;
        SizeChanged += OnBoundsChanged;
    }

    public string WidgetId { get; }
    public event Action<string, double, double, double, double>? BoundsChanged;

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
        _frameBorder.BorderThickness = editLayout ? new Thickness(2) : new Thickness(0);
        _frameBorder.BorderBrush = editLayout ? EditBorderBrush : Brushes.Transparent;
        Cursor = editLayout ? Cursors.SizeAll : Cursors.Arrow;
        ClickThroughHelper.Apply(this, editLayout);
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

    private void OnBoundsChanged(object? sender, EventArgs e)
    {
        if (_suppressBoundsEvent || !_editLayout)
        {
            return;
        }

        BoundsChanged?.Invoke(WidgetId, Left, Top, Width, Height);
    }
}
