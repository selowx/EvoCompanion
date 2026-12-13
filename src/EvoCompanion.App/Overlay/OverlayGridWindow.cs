using System.Windows;
using System.Windows.Media;

namespace EvoCompanion.App.Overlay;

/// <summary>
/// Full-screen click-through alignment grid displayed ONLY while Overlay Edit Layout mode is active.
/// </summary>
public sealed class OverlayGridWindow : Window
{
    public const double MinorGridStep = 20.0;
    public const double MajorGridStep = 100.0;

    private static readonly Pen MinorPen;
    private static readonly Pen MajorPen;
    private static readonly Pen CenterPen;

    static OverlayGridWindow()
    {
        MinorPen = new Pen(new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)), 1.0);
        MinorPen.Freeze();
        MajorPen = new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x8B, 0xE9, 0xFD)), 1.0);
        MajorPen.Freeze();
        CenterPen = new Pen(new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xB8, 0x6C)), 1.5);
        CenterPen.Freeze();
    }

    public OverlayGridWindow()
    {
        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        IsHitTestVisible = false;

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Always strictly click-through (even during Edit Layout) so user can drag overlay widgets over the grid
        ClickThroughHelper.Apply(this, editLayout: false);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        for (var x = 0.0; x <= w; x += MinorGridStep)
        {
            var pen = Math.Abs(x % MajorGridStep) < 0.01 ? MajorPen : MinorPen;
            dc.DrawLine(pen, new Point(x, 0), new Point(x, h));
        }

        for (var y = 0.0; y <= h; y += MinorGridStep)
        {
            var pen = Math.Abs(y % MajorGridStep) < 0.01 ? MajorPen : MinorPen;
            dc.DrawLine(pen, new Point(0, y), new Point(w, y));
        }

        // Primary screen center crosshairs
        var cx = SystemParameters.PrimaryScreenWidth * 0.5 - Left;
        var cy = SystemParameters.PrimaryScreenHeight * 0.5 - Top;
        dc.DrawLine(CenterPen, new Point(cx, 0), new Point(cx, h));
        dc.DrawLine(CenterPen, new Point(0, cy), new Point(w, cy));
    }
}
