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
    public void TrySetEditMode_RefusedWhileGameIsLive_AllowedWhenNotLive()
    {
        var allowedWhenLive = OverlayLayout.TrySetEditMode(true, GameStatus.Live, out var activeLive, out var reasonLive);
        Assert.False(allowedWhenLive);
        Assert.False(activeLive);
        Assert.False(string.IsNullOrEmpty(reasonLive));

        var allowedWhenPaused = OverlayLayout.TrySetEditMode(true, GameStatus.Paused, out var activePaused, out var reasonPaused);
        Assert.True(allowedWhenPaused);
        Assert.True(activePaused);
        Assert.Null(reasonPaused);

        var allowedWhenNotRunning = OverlayLayout.TrySetEditMode(true, GameStatus.NotRunning, out var activeOff, out var reasonOff);
        Assert.True(allowedWhenNotRunning);
        Assert.True(activeOff);
        Assert.Null(reasonOff);

        // Exiting edit mode is always allowed even if Live
        var exitWhenLive = OverlayLayout.TrySetEditMode(false, GameStatus.Live, out var activeAfterExit, out _);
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
