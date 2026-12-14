using System.Globalization;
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
    private static readonly Brush BannerBgBrush;
    private static readonly Pen BannerBorderPen;
    private static readonly Brush BannerTextBrush;
    private static readonly Typeface BannerTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    static OverlayGridWindow()
    {
        MinorPen = new Pen(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), 1.0);
        MinorPen.Freeze();
        MajorPen = new Pen(new SolidColorBrush(Color.FromArgb(0x52, 0x38, 0xBD, 0xF8)), 1.0);
        MajorPen.Freeze();
        CenterPen = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xF5, 0xA6, 0x23)), 1.5);
        CenterPen.Freeze();

        var bg = new SolidColorBrush(Color.FromArgb(0xE8, 0x0F, 0x12, 0x18));
        bg.Freeze();
        BannerBgBrush = bg;

        var borderBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23));
        borderBrush.Freeze();
        BannerBorderPen = new Pen(borderBrush, 1.0);
        BannerBorderPen.Freeze();

        var txt = new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4));
        txt.Freeze();
        BannerTextBrush = txt;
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

        // Top-center click-through instruction pill on primary monitor
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var text = new FormattedText(
            "EDIT OVERLAY LAYOUT  ·  Drag widgets to move  ·  Arrow keys nudge 1 px (Shift = 10 px)  ·  ESC to lock",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            BannerTypeface,
            12.0,
            BannerTextBrush,
            dpi);

        var padX = 16.0;
        var padY = 7.0;
        var rectW = text.Width + padX * 2;
        var rectH = text.Height + padY * 2;
        var rectX = cx - rectW * 0.5;
        var rectY = Math.Max(14.0, -Top + 14.0);

        dc.DrawRoundedRectangle(BannerBgBrush, BannerBorderPen, new Rect(rectX, rectY, rectW, rectH), 3.0, 3.0);
        dc.DrawText(text, new Point(rectX + padX, rectY + padY));
    }
}
