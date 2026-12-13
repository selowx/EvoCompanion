using EvoCompanion.Core.Config;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.App.Overlay;

public static class OverlayLayout
{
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

    public static bool ShouldBeVisible(
        bool widgetEnabled,
        bool hideWhenGameNotRunning,
        GameStatus gameStatus,
        bool editLayout)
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

        return true;
    }

    public static bool TrySetEditMode(
        bool requestedEdit,
        GameStatus currentStatus,
        out bool activeEditMode,
        out string? refusalReason)
    {
        if (requestedEdit && !ClickThroughHelper.CanEnterEditLayout(currentStatus))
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
