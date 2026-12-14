using System.Windows;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.App.Overlay;

public sealed class OverlayManager : IDisposable
{
    private const string BlinkerWidgetId = "blinker.indicator";

    private readonly Bootstrapper _app;
    private readonly Dictionary<string, OverlayWidgetDef> _definitions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OverlayWindow> _windows = new(StringComparer.Ordinal);
    private OverlayGridWindow? _gridWindow;
    private bool _editLayout;
    private bool _killSwitchEngaged;
    private bool _blinkerIsOff;
    private bool _snapToGrid = true;
    private GameStatus? _lastSyncedStatus;
    private bool _lastSyncedKillSwitch;
    private bool _lastSyncedBlinkerOff;
    private bool _lastSyncedEditLayout;
    private bool _lastSyncedSnapToGrid;
    private bool _disposed;

    public OverlayManager(Bootstrapper app)
    {
        _app = app ?? throw new ArgumentNullException(nameof(app));

        foreach (var factory in _app.UiFactories)
        {
            foreach (var def in factory.OverlayWidgets)
            {
                _definitions[def.Id] = def;
            }
        }
    }

    public event Action<string, double, double>? WidgetPositionChanged;

    public IReadOnlyCollection<OverlayWidgetDef> Widgets => _definitions.Values;
    public bool IsEditLayoutMode => _editLayout;
    public bool SnapToGrid
    {
        get => _snapToGrid;
        set
        {
            _snapToGrid = value;
            SyncWindows(_app.TelemetryHub.Latest.Status);
        }
    }

    public OverlayWidgetLayout GetLayout(string widgetId)
    {
        if (!_definitions.TryGetValue(widgetId, out var def))
        {
            return new OverlayWidgetLayout();
        }

        if (_app.AppSettings.OverlayLayout.TryGetValue(widgetId, out var stored))
        {
            return OverlayLayout.Sanitize(stored, def.DefaultSize.Width, def.DefaultSize.Height);
        }

        var index = 0;
        foreach (var key in _definitions.Keys)
        {
            if (string.Equals(key, widgetId, StringComparison.Ordinal))
            {
                break;
            }

            index++;
        }

        return new OverlayWidgetLayout
        {
            Enabled = false,
            Left = 40,
            Top = 40 + index * 105,
            Width = def.DefaultSize.Width,
            Height = def.DefaultSize.Height,
            Opacity = 0.90,
            Scale = 1.0
        };
    }

    public void UpdateWidgetLayout(string widgetId, OverlayWidgetLayout layout)
    {
        if (!_definitions.TryGetValue(widgetId, out var def))
        {
            return;
        }

        var sanitized = OverlayLayout.Sanitize(layout, def.DefaultSize.Width, def.DefaultSize.Height);
        var map = new Dictionary<string, OverlayWidgetLayout>(_app.AppSettings.OverlayLayout, StringComparer.Ordinal)
        {
            [widgetId] = sanitized
        };

        _app.UpdateAppSettings(_app.AppSettings with { OverlayLayout = map });
        SyncWindows(_app.TelemetryHub.Latest.Status);
    }

    public bool TrySetEditLayout(bool requested, out string? refusalReason)
    {
        var status = _app.TelemetryHub.Latest.Status;
        if (!OverlayLayout.TrySetEditMode(requested, status, out var active, out refusalReason, allowWhileLive: true))
        {
            return false;
        }

        _editLayout = active;
        SyncWindows(status);
        return true;
    }

    public void ExitEditLayout()
    {
        if (!_editLayout)
        {
            return;
        }

        _editLayout = false;
        SyncWindows(_app.TelemetryHub.Latest.Status);
    }

    public void SetHideWhenGameNotRunning(bool hide)
    {
        _app.UpdateAppSettings(_app.AppSettings with { HideOverlaysWhenGameNotRunning = hide });
        SyncWindows(_app.TelemetryHub.Latest.Status);
    }

    public void SetOnlyShowWhenLive(bool onlyLive)
    {
        _app.UpdateAppSettings(_app.AppSettings with { OnlyShowOverlaysWhenLive = onlyLive });
        SyncWindows(_app.TelemetryHub.Latest.Status);
    }

    public void SetAutoHideBlinkerWhenOff(bool autoHide)
    {
        _app.UpdateAppSettings(_app.AppSettings with { AutoHideBlinkerOverlayWhenOff = autoHide });
        SyncWindows(_app.TelemetryHub.Latest.Status);
    }

    public void ResetAllLayouts()
    {
        _editLayout = false;
        _snapToGrid = true;

        var resetMap = new Dictionary<string, OverlayWidgetLayout>(StringComparer.Ordinal);
        var index = 0;
        foreach (var (id, def) in _definitions)
        {
            var wasEnabled = _app.AppSettings.OverlayLayout.TryGetValue(id, out var existing) && existing.Enabled;
            resetMap[id] = new OverlayWidgetLayout
            {
                Enabled = wasEnabled,
                Left = 40,
                Top = 40 + index * 105,
                Width = def.DefaultSize.Width,
                Height = def.DefaultSize.Height,
                Opacity = 0.90,
                Scale = 1.0
            };
            index++;
        }

        _app.UpdateAppSettings(_app.AppSettings with
        {
            HideOverlaysWhenGameNotRunning = true,
            OnlyShowOverlaysWhenLive = true,
            AutoHideBlinkerOverlayWhenOff = false,
            OverlayLayout = resetMap
        });
        SyncWindows(_app.TelemetryHub.Latest.Status);
    }

    public void Refresh(GameStatus currentStatus, bool killSwitchEngaged = false, bool blinkerIsOff = false)
    {
        if (_disposed)
        {
            return;
        }

        _killSwitchEngaged = killSwitchEngaged;
        _blinkerIsOff = blinkerIsOff;

        // Avoid 30 Hz Win32 SetWindowLong/ApplyLayout churn when nothing changed.
        if (_lastSyncedStatus == currentStatus &&
            _lastSyncedKillSwitch == killSwitchEngaged &&
            _lastSyncedBlinkerOff == blinkerIsOff &&
            _lastSyncedEditLayout == _editLayout &&
            _lastSyncedSnapToGrid == _snapToGrid)
        {
            return;
        }

        SyncWindows(currentStatus);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseGridWindow();
        foreach (var win in _windows.Values)
        {
            win.Close();
        }

        _windows.Clear();
    }

    private void SyncGridWindow()
    {
        if (_editLayout)
        {
            if (_gridWindow is null)
            {
                _gridWindow = new OverlayGridWindow();
                _gridWindow.Show();
            }
        }
        else
        {
            CloseGridWindow();
        }
    }

    private void CloseGridWindow()
    {
        if (_gridWindow is not null)
        {
            _gridWindow.Close();
            _gridWindow = null;
        }
    }

    private void SyncWindows(GameStatus status)
    {
        _lastSyncedStatus = status;
        _lastSyncedKillSwitch = _killSwitchEngaged;
        _lastSyncedBlinkerOff = _blinkerIsOff;
        _lastSyncedEditLayout = _editLayout;
        _lastSyncedSnapToGrid = _snapToGrid;
        SyncGridWindow();

        foreach (var (id, def) in _definitions)
        {
            var layout = GetLayout(id);
            var autoHidden = _app.AppSettings.AutoHideBlinkerOverlayWhenOff &&
                             _blinkerIsOff &&
                             string.Equals(id, BlinkerWidgetId, StringComparison.Ordinal);

            var shouldShow = OverlayLayout.ShouldBeVisible(
                layout.Enabled,
                _app.AppSettings.HideOverlaysWhenGameNotRunning,
                status,
                _editLayout,
                _app.AppSettings.OnlyShowOverlaysWhenLive,
                autoHidden);

            if (!layout.Enabled)
            {
                if (_windows.Remove(id, out var existing))
                {
                    existing.Close();
                }

                continue;
            }

            if (!_windows.TryGetValue(id, out var window))
            {
                var content = def.CreateContent(_app.UiContext);
                window = new OverlayWindow(id, def.DisplayName, content, layout);
                window.BoundsChanged += OnOverlayBoundsChanged;
                window.EscapePressed += ExitEditLayout;
                _windows[id] = window;
            }
            else
            {
                window.ApplyLayout(layout);
            }

            window.SetEditLayout(_editLayout, _snapToGrid);
            window.SetKillSwitchEngaged(_killSwitchEngaged);

            if (shouldShow)
            {
                if (!window.IsVisible)
                {
                    window.Show();
                }
            }
            else if (window.IsVisible)
            {
                window.Hide();
            }
        }
    }

    private void OnOverlayBoundsChanged(string widgetId, double left, double top, double width, double height)
    {
        if (_disposed)
        {
            return;
        }

        var current = GetLayout(widgetId);
        var updated = current with { Left = left, Top = top, Width = width, Height = height };
        var map = new Dictionary<string, OverlayWidgetLayout>(_app.AppSettings.OverlayLayout, StringComparer.Ordinal)
        {
            [widgetId] = updated
        };
        _app.UpdateAppSettings(_app.AppSettings with { OverlayLayout = map });
        WidgetPositionChanged?.Invoke(widgetId, left, top);
    }
}
