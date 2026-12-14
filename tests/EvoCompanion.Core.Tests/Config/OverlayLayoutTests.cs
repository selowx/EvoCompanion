using System.IO;
using EvoCompanion.App.Overlay;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Telemetry;
using Xunit;

namespace EvoCompanion.Core.Tests.Config;

public sealed class OverlayLayoutTests
{
    [Fact]
    public void ComputeExtendedStyle_NormalMode_SetsLayeredTransparentNoActivateToolWindow()
    {
        var style = ClickThroughHelper.ComputeExtendedStyle(0L, editLayout: false);

        Assert.True((style & ClickThroughHelper.WsExLayered) != 0);
        Assert.True((style & ClickThroughHelper.WsExTransparent) != 0);
        Assert.True((style & ClickThroughHelper.WsExNoActivate) != 0);
        Assert.True((style & ClickThroughHelper.WsExToolWindow) != 0);
    }

    [Fact]
    public void ComputeExtendedStyle_EditLayout_RemovesOnlyWsExTransparent()
    {
        var normal = ClickThroughHelper.ComputeExtendedStyle(0x00000100L, editLayout: false);
        var edit = ClickThroughHelper.ComputeExtendedStyle(normal, editLayout: true);

        Assert.True((edit & ClickThroughHelper.WsExLayered) != 0);
        Assert.True((edit & ClickThroughHelper.WsExNoActivate) != 0);
        Assert.True((edit & ClickThroughHelper.WsExToolWindow) != 0);
        Assert.True((edit & ClickThroughHelper.WsExTransparent) == 0);
        // Preserves existing unrelated bits
        Assert.True((edit & 0x00000100L) != 0);
    }

    [Fact]
    public void TrySetEditMode_RespectsAllowWhileLiveFlag()
    {
        // Default allows editing while Live (so overlays can be aligned over in-game HUD, exiting via ESC)
        var allowedDefaultLive = OverlayLayout.TrySetEditMode(true, GameStatus.Live, out var activeDefaultLive, out var reasonDefaultLive);
        Assert.True(allowedDefaultLive);
        Assert.True(activeDefaultLive);
        Assert.Null(reasonDefaultLive);

        // Strict guard option refuses while Live and allows when paused/not running
        var allowedWhenLive = OverlayLayout.TrySetEditMode(true, GameStatus.Live, out var activeLive, out var reasonLive, allowWhileLive: false);
        Assert.False(allowedWhenLive);
        Assert.False(activeLive);
        Assert.False(string.IsNullOrEmpty(reasonLive));

        var allowedWhenPaused = OverlayLayout.TrySetEditMode(true, GameStatus.Paused, out var activePaused, out var reasonPaused, allowWhileLive: false);
        Assert.True(allowedWhenPaused);
        Assert.True(activePaused);
        Assert.Null(reasonPaused);

        var allowedWhenNotRunning = OverlayLayout.TrySetEditMode(true, GameStatus.NotRunning, out var activeOff, out var reasonOff, allowWhileLive: false);
        Assert.True(allowedWhenNotRunning);
        Assert.True(activeOff);
        Assert.Null(reasonOff);

        // Exiting edit mode is always allowed even if Live
        var exitWhenLive = OverlayLayout.TrySetEditMode(false, GameStatus.Live, out var activeAfterExit, out _, allowWhileLive: false);
        Assert.True(exitWhenLive);
        Assert.False(activeAfterExit);
    }

    [Fact]
    public void ShouldBeVisible_RespectsEnabledHideWhenNotRunningAndEditMode()
    {
        Assert.False(OverlayLayout.ShouldBeVisible(false, true, GameStatus.Live, false));
        Assert.False(OverlayLayout.ShouldBeVisible(true, true, GameStatus.NotRunning, false));
        Assert.True(OverlayLayout.ShouldBeVisible(true, true, GameStatus.NotRunning, editLayout: true));
        Assert.True(OverlayLayout.ShouldBeVisible(true, false, GameStatus.NotRunning, false));
        Assert.True(OverlayLayout.ShouldBeVisible(true, true, GameStatus.Live, false));

        // OnlyShowWhenLive hides overlays in menus/pause, but never hides during Edit Layout
        Assert.False(OverlayLayout.ShouldBeVisible(true, true, GameStatus.Menu, false, onlyShowWhenLive: true));
        Assert.False(OverlayLayout.ShouldBeVisible(true, true, GameStatus.Paused, false, onlyShowWhenLive: true));
        Assert.True(OverlayLayout.ShouldBeVisible(true, true, GameStatus.Live, false, onlyShowWhenLive: true));
        Assert.True(OverlayLayout.ShouldBeVisible(true, true, GameStatus.Menu, editLayout: true, onlyShowWhenLive: true));

        // Auto-hidden (e.g. Blinker when OFF) hides while driving, stays visible in Edit Layout
        Assert.False(OverlayLayout.ShouldBeVisible(true, true, GameStatus.Live, false, onlyShowWhenLive: true, autoHidden: true));
        Assert.True(OverlayLayout.ShouldBeVisible(true, true, GameStatus.Live, editLayout: true, onlyShowWhenLive: true, autoHidden: true));
    }

    [Fact]
    public void ComputeScaledWindowSize_ScalesLogicalDimensionsAndAddsBannerHeadroom()
    {
        var (w1, h1) = OverlayLayout.ComputeScaledWindowSize(116, 86, 1.5);
        Assert.Equal(174.0, w1);
        Assert.Equal(129.0, h1);

        var (w2, h2) = OverlayLayout.ComputeScaledWindowSize(116, 86, 1.0, showPausedBanner: true, showEditTag: true, borderThickness: 1.5);
        Assert.Equal(119.0, w2);
        Assert.Equal(86.0 + OverlayLayout.PausedBannerHeight + OverlayLayout.EditTagHeight + 3.0, h2);
    }

    [Fact]
    public void SnapToGridOrCenter_SnapsLeftRightCenterAndScreenCrosshair()
    {
        // Screen 1920x1080 -> center (960, 540), grid 20 px, widget 110x82
        // 1. Near horizontal screen center (left=908 -> center=963, within 14px of 960) -> snaps exact center (left=905)
        var (cx, _) = OverlayLayout.SnapToGridOrCenter(908, 100, 110, 82, 20, 960, 540);
        Assert.Equal(905.0, cx, 3);

        // 2. Right edge very close to 400 (left=289 -> right=399, err=1; left err=9; center=344 err=4) -> snaps right edge to 400 (left=290)
        var (rx, _) = OverlayLayout.SnapToGridOrCenter(289, 100, 110, 82, 20, 960, 540);
        Assert.Equal(290.0, rx, 3);

        // 3. Left edge very close to 200 (left=201 -> left err=1; center=256 err=4; right=311 err=9) -> snaps left edge to 200
        var (lx, _) = OverlayLayout.SnapToGridOrCenter(201, 100, 110, 82, 20, 960, 540);
        Assert.Equal(200.0, lx, 3);
    }

    [Fact]
    public void OverlayLayout_PersistenceRoundTripThroughJsonConfigStore_PreservesAllFields()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "evocompanion_overlay_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new JsonConfigStore(tempDir);
            var settings = new AppSettings
            {
                HideOverlaysWhenGameNotRunning = false,
                OverlayLayout = new Dictionary<string, OverlayWidgetLayout>(StringComparer.Ordinal)
                {
                    ["tcu.gear"] = new OverlayWidgetLayout
                    {
                        Enabled = true,
                        Left = 1420,
                        Top = 820,
                        Width = 110,
                        Height = 82,
                        Opacity = 0.85,
                        Scale = 1.25
                    },
                    ["ffb.clipbar"] = new OverlayWidgetLayout
                    {
                        Enabled = true,
                        Left = 800,
                        Top = 940,
                        Width = 220,
                        Height = 44,
                        Opacity = 0.95,
                        Scale = 1.0
                    }
                }
            };

            store.Save("settings.json", settings);
            var reloaded = store.Load<AppSettings>("settings.json").Sanitize();

            Assert.False(reloaded.HideOverlaysWhenGameNotRunning);
            Assert.Equal(2, reloaded.OverlayLayout.Count);
            Assert.True(reloaded.OverlayLayout["tcu.gear"].Enabled);
            Assert.Equal(1420, reloaded.OverlayLayout["tcu.gear"].Left);
            Assert.Equal(820, reloaded.OverlayLayout["tcu.gear"].Top);
            Assert.Equal(0.85, reloaded.OverlayLayout["tcu.gear"].Opacity);
            Assert.Equal(1.25, reloaded.OverlayLayout["tcu.gear"].Scale);
            Assert.Equal(940, reloaded.OverlayLayout["ffb.clipbar"].Top);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
