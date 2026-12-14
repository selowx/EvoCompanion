using EvoCompanion.Core.Config;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.App.Overlay;

public static class OverlayLayout
{
    public const double PausedBannerHeight = 18.0;
    public const double EditTagHeight = 16.0;

    public static OverlayWidgetLayout Sanitize(OverlayWidgetLayout layout, double defaultWidth = 220, double defaultHeight = 80)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var width = double.IsFinite(layout.Width) && layout.Width >= 40 ? layout.Width : defaultWidth;
        var height = double.IsFinite(layout.Height) && layout.Height >= 30 ? layout.Height : defaultHeight;
        var left = double.IsFinite(layout.Left) ? layout.Left : 40;
        var top = double.IsFinite(layout.Top) ? layout.Top : 40;
        var opacity = double.IsFinite(layout.Opacity) ? Math.Clamp(layout.Opacity, 0.15, 1.0) : 0.9;
        var scale = double.IsFinite(layout.Scale) ? Math.Clamp(layout.Scale, 0.5, 2.5) : 1.0;

        return layout with
        {
            Left = left,
            Top = top,
            Width = width,
            Height = height,
            Opacity = opacity,
            Scale = scale
        };
    }

    public static (double WindowWidth, double WindowHeight) ComputeScaledWindowSize(
        double baseWidth,
        double baseHeight,
        double scale,
        bool showPausedBanner = false,
        bool showEditTag = false,
        double borderThickness = 0.0)
    {
        var s = double.IsFinite(scale) ? Math.Clamp(scale, 0.5, 2.5) : 1.0;
        var extraHeight = (showPausedBanner ? PausedBannerHeight : 0.0) + (showEditTag ? EditTagHeight : 0.0);
        var pad = Math.Max(0.0, borderThickness) * 2.0;
        return (Math.Round(baseWidth * s + pad), Math.Round(baseHeight * s + extraHeight + pad));
    }

    public static bool ShouldBeVisible(
        bool widgetEnabled,
        bool hideWhenGameNotRunning,
        GameStatus gameStatus,
        bool editLayout,
        bool onlyShowWhenLive = false,
        bool autoHidden = false)
    {
        if (!widgetEnabled)
        {
            return false;
        }

        if (editLayout)
        {
            return true;
        }

        if (hideWhenGameNotRunning && gameStatus == GameStatus.NotRunning)
        {
            return false;
        }

        if (onlyShowWhenLive && gameStatus != GameStatus.Live)
        {
            return false;
        }

        if (autoHidden)
        {
            return false;
        }

        return true;
    }

    public static (double Left, double Top) SnapToGridOrCenter(
        double left,
        double top,
        double width,
        double height,
        double gridSize,
        double screenCenterX,
        double screenCenterY,
        double centerMagnetPx = 14.0)
    {
        var snappedX = SnapAxis(left, width, gridSize, screenCenterX, centerMagnetPx);
        var snappedY = SnapAxis(top, height, gridSize, screenCenterY, centerMagnetPx);
        return (snappedX, snappedY);
    }

    private static double SnapAxis(
        double pos,
        double size,
        double gridSize,
        double screenCenter,
        double centerMagnetPx)
    {
        // Priority 1: Magnetic snap widget center onto the screen center crosshair
        var widgetCenter = pos + size * 0.5;
        if (Math.Abs(widgetCenter - screenCenter) <= centerMagnetPx)
        {
            return screenCenter - size * 0.5;
        }

        if (gridSize <= 0.0)
        {
            return pos;
        }

        // Priority 2: Pick whichever widget anchor (Left/Top edge, Center, or Right/Bottom edge)
        // is closest to any grid line so widgets align cleanly on either side or centered!
        var leftTarget = Math.Round(pos / gridSize) * gridSize;
        var leftErr = Math.Abs(leftTarget - pos);

        var centerGridTarget = Math.Round(widgetCenter / gridSize) * gridSize;
        var centerPos = centerGridTarget - size * 0.5;
        var centerErr = Math.Abs(centerGridTarget - widgetCenter);

        var farEdge = pos + size;
        var farGridTarget = Math.Round(farEdge / gridSize) * gridSize;
        var farPos = farGridTarget - size;
        var farErr = Math.Abs(farGridTarget - farEdge);

        if (centerErr <= leftErr && centerErr <= farErr)
        {
            return centerPos;
        }

        if (farErr < leftErr)
        {
            return farPos;
        }

        return leftTarget;
    }

    public static bool TrySetEditMode(
        bool requestedEdit,
        GameStatus currentStatus,
        out bool activeEditMode,
        out string? refusalReason,
        bool allowWhileLive = true)
    {
        if (requestedEdit && !allowWhileLive && !ClickThroughHelper.CanEnterEditLayout(currentStatus))
        {
            activeEditMode = false;
            refusalReason = "Overlay Edit Layout mode is blocked while the game is Live. Pause or return to menus first.";
            return false;
        }

        activeEditMode = requestedEdit;
        refusalReason = null;
        return true;
    }
}
