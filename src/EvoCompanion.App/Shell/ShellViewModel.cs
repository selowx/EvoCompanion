using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.App.Overlay;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Telemetry.Mock.Scenarios;

namespace EvoCompanion.App.Shell;

public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly Bootstrapper _app;
    private readonly OverlayManager _overlayManager;
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _learnTimeoutTimer;
    private readonly List<NotificationMessage> _notifBuffer = new(32);

    private BindingRowViewModel? _learningRow;
    private ActionBindingRowViewModel? _learningActionRow;
    private long _lastLogVersion = -1;

    public ShellViewModel(Bootstrapper app)
    {
        _app = app ?? throw new ArgumentNullException(nameof(app));
        _overlayManager = new OverlayManager(_app);
        FirstRunWizard = new FirstRunWizardViewModel(_app, msg => NotificationBanner = msg);

        _selectedTelemetrySource = _app.AppSettings.TelemetrySource;
        _selectedMockScenario = _app.AppSettings.MockScenario;
        _masterEnabled = _app.DispatcherService.MasterEnabled;
        _hideOverlaysWhenGameNotRunning = _app.AppSettings.HideOverlaysWhenGameNotRunning;

        TelemetrySources = Enum.GetValues<TelemetrySourceKind>();
        MockScenarios = ScenarioCatalog.Names;

        BuildBindingRows();
        BuildModuleTabs();
        BuildOverlayRows();

        _app.InputService.EscapePressed += OnGlobalEscapePressed;

        _refreshTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(33) // ~30 Hz UI snapshot refresh
        };
        _refreshTimer.Tick += OnRefreshTick;
        _refreshTimer.Start();

        _learnTimeoutTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _learnTimeoutTimer.Tick += (_, _) => CancelLearning("Binding learn timed out (10 s).");
    }

    public TelemetrySourceKind[] TelemetrySources { get; }
    public IReadOnlyList<string> MockScenarios { get; }
    public FirstRunWizardViewModel FirstRunWizard { get; }
    public ObservableCollection<BindingRowViewModel> InputBindingRows { get; } = [];
    public ObservableCollection<ActionBindingRowViewModel> ActionBindingRows { get; } = [];
    public ObservableCollection<ModuleTabItem> ModuleTabs { get; } = [];
    public ObservableCollection<OverlayRowViewModel> OverlayRows { get; } = [];

    [ObservableProperty] private bool _hideOverlaysWhenGameNotRunning = true;
    [ObservableProperty] private bool _editOverlayLayoutMode;
    [ObservableProperty] private bool _snapOverlaysToGrid = true;

    [ObservableProperty] private TelemetrySourceKind _selectedTelemetrySource;
    [ObservableProperty] private string _selectedMockScenario;

    // Dashboard properties
    [ObservableProperty] private string _sourceStatus = "Waiting";
    [ObservableProperty] private string _gameStatusText = "NotRunning";
    [ObservableProperty] private string _currentCar = "(none)";
    [ObservableProperty] private string _tickStats = "0.0 Hz / 0.00 ms";
    [ObservableProperty] private long _droppedActions;
    [ObservableProperty] private string _vJoyStatus = "Checking...";
    [ObservableProperty] private bool _masterEnabled;
    [ObservableProperty] private string _killSwitchStatus = "Disengaged";
    [ObservableProperty] private string _notificationBanner = string.Empty;

    // Telemetry page properties
    [ObservableProperty] private string _gearText = "N";
    [ObservableProperty] private string _rpmText = "0 / 0";
    [ObservableProperty] private string _speedText = "0.0 km/h";
    [ObservableProperty] private string _pedalsText = "Thr 0.00 | Brk 0.00 | Clt 0.00";
    [ObservableProperty] private string _steerGText = "Steer 0.0 deg | LatG 0.00 | LongG 0.00";
    [ObservableProperty] private string _ffbText = "0.000";
    [ObservableProperty] private string _flagsText = "ABS=False TC=False Pit=False Fresh=False";
    [ObservableProperty] private string _indicatorsText = "n/a";
    [ObservableProperty] private string _driveModeText = "n/a";

    // Log page
    [ObservableProperty] private string _logText = string.Empty;

    partial void OnMasterEnabledChanged(bool value)
    {
        _app.DispatcherService.MasterEnabled = value;
    }

    partial void OnHideOverlaysWhenGameNotRunningChanged(bool value)
    {
        _overlayManager.SetHideWhenGameNotRunning(value);
    }

    partial void OnSnapOverlaysToGridChanged(bool value)
    {
        _overlayManager.SnapToGrid = value;
    }

    partial void OnEditOverlayLayoutModeChanged(bool value)
    {
        if (!_overlayManager.TrySetEditLayout(value, out var reason))
        {
            if (!string.IsNullOrEmpty(reason))
            {
                NotificationBanner = reason;
            }

            if (EditOverlayLayoutMode)
            {
                EditOverlayLayoutMode = false;
            }
        }
    }

    [RelayCommand]
    private void ToggleKillSwitch()
    {
        _app.DispatcherService.ToggleKillSwitch();
        KillSwitchStatus = _app.DispatcherService.KillSwitchEngaged ? "ENGAGED (All Released)" : "Disengaged";
    }

    [RelayCommand]
    private void ApplyTelemetrySource()
    {
        var updated = _app.AppSettings with
        {
            TelemetrySource = SelectedTelemetrySource,
            MockScenario = SelectedMockScenario
        };
        _app.UpdateAppSettings(updated, restartTelemetry: true);
        NotificationBanner = $"Switched telemetry source to {SelectedTelemetrySource}.";
    }

    [RelayCommand]
    private void DismissNotification()
    {
        NotificationBanner = string.Empty;
    }

    public void Dispose()
    {
        _app.InputService.EscapePressed -= OnGlobalEscapePressed;
        _refreshTimer.Stop();
        _learnTimeoutTimer.Stop();
        _app.InputService.CancelLearn();
        _overlayManager.Dispose();
    }

    private void OnGlobalEscapePressed()
    {
        if (!_overlayManager.IsEditLayoutMode)
        {
            return;
        }

        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (EditOverlayLayoutMode || _overlayManager.IsEditLayoutMode)
            {
                _overlayManager.ExitEditLayout();
                EditOverlayLayoutMode = false;
                NotificationBanner = "Exited Overlay Edit Layout mode (ESC).";
            }
        });
    }

    private void OnRefreshTick(object? sender, EventArgs e)
    {
        var frame = _app.TelemetryHub.Latest;
        var session = _app.TelemetryHub.CurrentSession;

        SourceStatus = $"{_app.TelemetryService.SourceName} — {_app.TelemetryService.State}";
        GameStatusText = frame.IsFresh ? $"{frame.Status} (Fresh)" : $"{frame.Status} (Stale)";
        CurrentCar = session is null ? "(none)" : $"{session.CarDisplayName} [{session.CarId}]";
        TickStats = $"{_app.ModuleThreadService.ActualHz:F1} Hz / max {_app.ModuleThreadService.MaxTickMs:F2} ms";
        DroppedActions = _app.DispatcherService.DroppedCount;
        VJoyStatus = _app.DispatcherService.IsVJoyAvailable ? "Available" : "Unavailable (optional)";
        KillSwitchStatus = _app.DispatcherService.KillSwitchEngaged ? "ENGAGED (All Released)" : "Disengaged";
        if (MasterEnabled != _app.DispatcherService.MasterEnabled)
        {
            MasterEnabled = _app.DispatcherService.MasterEnabled;
        }

        GearText = frame.Gear switch
        {
            -1 => "R",
            0 => "N",
            _ => frame.Gear.ToString(CultureInfo.InvariantCulture)
        };
        RpmText = $"{frame.Rpm:F0} / {frame.MaxRpm:F0}";
        SpeedText = $"{frame.SpeedKmh:F1} km/h";
        PedalsText = $"Thr {frame.Throttle:F2} | Brk {frame.Brake:F2} | Clt {frame.Clutch:F2}";
        var steerStr = frame.SteerDegrees.HasValue ? $"{frame.SteerDegrees.Value:F1} deg" : $"{frame.SteerNormalized:F2} norm";
        SteerGText = $"Steer {steerStr} | LatG {frame.LatG:F2} | LongG {frame.LongG:F2}";
        FfbText = $"{frame.FinalFf:F3}";
        FlagsText = $"ABS={frame.AbsActive} TC={frame.TcActive} Pit={frame.InPit} Fresh={frame.IsFresh}";
        IndicatorsText = frame.Indicators?.ToString() ?? "Not exposed";
        DriveModeText = !string.IsNullOrWhiteSpace(frame.PerformanceModeName)
            ? $"{frame.PerformanceModeName} (idx {frame.PerformanceModeIndex}/{frame.PerformanceModeMax})"
            : "n/a";

        _notifBuffer.Clear();
        if (_app.DiagnosticsHub.DrainNotifications(_notifBuffer) > 0)
        {
            var latest = _notifBuffer[^1];
            NotificationBanner = $"[{latest.Level}] ({latest.ModuleId}) {latest.Text}";
        }

        var logVersion = _app.LogSink.Version;
        if (logVersion != _lastLogVersion)
        {
            _lastLogVersion = logVersion;
            var lines = _app.LogSink.Snapshot();
            LogText = string.Join(Environment.NewLine, lines);
        }

        _overlayManager.Refresh(frame.Status, _app.DispatcherService.KillSwitchEngaged);
        if (EditOverlayLayoutMode != _overlayManager.IsEditLayoutMode)
        {
            EditOverlayLayoutMode = _overlayManager.IsEditLayoutMode;
        }
    }

    private void BuildBindingRows()
    {
        InputBindingRows.Clear();
        foreach (var def in _app.CoreInputs)
        {
            InputBindingRows.Add(CreateInputRow("core", def));
        }

        foreach (var def in _app.ModuleHost.DeclaredInputs)
        {
            var group = ExtractGroup(def.Id);
            InputBindingRows.Add(CreateInputRow(group, def));
        }

        ActionBindingRows.Clear();
        foreach (var def in _app.ModuleHost.DeclaredActions)
        {
            var group = ExtractGroup(def.Id);
            var (kind, arg) = DescribeOutputBinding(
                _app.Bindings.Actions.TryGetValue(def.Id, out var ob) ? ob : null);
            ActionBindingRows.Add(new ActionBindingRowViewModel(
                group,
                def,
                kind,
                arg,
                StartLearningActionKey,
                ApplyActionBinding,
                ClearActionBinding));
        }
    }

    private BindingRowViewModel CreateInputRow(string group, LogicalInputDef def)
    {
        var summary = _app.Bindings.Inputs.TryGetValue(def.Id, out var list) && list.Count > 0
            ? string.Join(", ", list.Select(FormatInputBinding))
            : "(Unbound)";
        return new BindingRowViewModel(group, def, summary, StartLearningInput, ClearInputBinding);
    }

    private void StartLearningInput(BindingRowViewModel row)
    {
        CancelLearning(null);
        _learningRow = row;
        row.IsLearning = true;
        row.BindingSummary = "Press a key, wheel button, or move an axis (10s)...";
        _learnTimeoutTimer.Start();

        _app.InputService.BeginLearn(learned =>
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                _learnTimeoutTimer.Stop();
                if (_learningRow is null)
                {
                    return;
                }

                var target = _learningRow;
                _learningRow = null;
                target.IsLearning = false;

                var updatedInputs = new Dictionary<string, List<InputBinding>>(_app.Bindings.Inputs, StringComparer.Ordinal)
                {
                    [target.InputId] = [learned]
                };

                _app.SaveBindings(_app.Bindings with { Inputs = updatedInputs });
                target.BindingSummary = FormatInputBinding(learned);
                NotificationBanner = $"Bound '{target.InputId}' to {target.BindingSummary}.";
            });
        });
    }

    private void StartLearningActionKey(ActionBindingRowViewModel row)
    {
        CancelLearning(null);
        _learningActionRow = row;
        row.IsLearning = true;
        row.OutputKind = "Key";
        row.OutputArg = "Press any keyboard key (10s)...";
        _learnTimeoutTimer.Start();

        _app.InputService.BeginLearn(learned =>
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                _learnTimeoutTimer.Stop();
                if (_learningActionRow is null)
                {
                    return;
                }

                var target = _learningActionRow;
                _learningActionRow = null;
                target.IsLearning = false;

                if (learned is not KeyInputBinding kb)
                {
                    var (origKind, origArg) = DescribeOutputBinding(
                        _app.Bindings.Actions.TryGetValue(target.ActionId, out var existing) ? existing : null);
                    target.OutputKind = origKind;
                    target.OutputArg = origArg;
                    NotificationBanner = "Output Learn Key expects a keyboard key (for vJoy outputs, select VJoyButton and enter e.g. 1:1).";
                    return;
                }

                var binding = new KeyOutput(kb.ScanCode, kb.Extended);
                var updatedActions = new Dictionary<string, OutputBinding>(_app.Bindings.Actions, StringComparer.Ordinal)
                {
                    [target.ActionId] = binding
                };
                _app.SaveBindings(_app.Bindings with { Actions = updatedActions });

                target.OutputKind = "Key";
                target.OutputArg = KeyNameHelper.FormatKey(kb.ScanCode, kb.Extended);
                NotificationBanner = $"Bound output '{target.ActionId}' to Key {target.OutputArg}.";
            });
        });
    }

    private void CancelLearning(string? message)
    {
        _learnTimeoutTimer.Stop();
        _app.InputService.CancelLearn();
        if (_learningRow is not null)
        {
            _learningRow.IsLearning = false;
            var id = _learningRow.InputId;
            _learningRow.BindingSummary = _app.Bindings.Inputs.TryGetValue(id, out var list) && list.Count > 0
                ? string.Join(", ", list.Select(FormatInputBinding))
                : "(Unbound)";
            _learningRow = null;
        }

        if (_learningActionRow is not null)
        {
            _learningActionRow.IsLearning = false;
            var (kind, arg) = DescribeOutputBinding(
                _app.Bindings.Actions.TryGetValue(_learningActionRow.ActionId, out var ob) ? ob : null);
            _learningActionRow.OutputKind = kind;
            _learningActionRow.OutputArg = arg;
            _learningActionRow = null;
        }

        if (!string.IsNullOrEmpty(message))
        {
            NotificationBanner = message;
        }
    }

    private void ClearInputBinding(BindingRowViewModel row)
    {
        var updatedInputs = new Dictionary<string, List<InputBinding>>(_app.Bindings.Inputs, StringComparer.Ordinal);
        updatedInputs.Remove(row.InputId);
        _app.SaveBindings(_app.Bindings with { Inputs = updatedInputs });
        row.BindingSummary = "(Unbound)";
    }

    private void ApplyActionBinding(ActionBindingRowViewModel row)
    {
        if (!TryParseOutputBinding(row.OutputKind, row.OutputArg, out var binding))
        {
            NotificationBanner = $"Invalid output binding '{row.OutputKind} {row.OutputArg}'. Use e.g. Key '0x1E' or VJoyButton '1:1'.";
            return;
        }

        var updatedActions = new Dictionary<string, OutputBinding>(_app.Bindings.Actions, StringComparer.Ordinal);
        if (binding is null)
        {
            updatedActions.Remove(row.ActionId);
        }
        else
        {
            updatedActions[row.ActionId] = binding;
        }

        _app.SaveBindings(_app.Bindings with { Actions = updatedActions });
        NotificationBanner = $"Updated output binding for '{row.ActionId}'.";
    }

    private void ClearActionBinding(ActionBindingRowViewModel row)
    {
        var updatedActions = new Dictionary<string, OutputBinding>(_app.Bindings.Actions, StringComparer.Ordinal);
        updatedActions.Remove(row.ActionId);
        _app.SaveBindings(_app.Bindings with { Actions = updatedActions });
        row.OutputKind = "Unbound";
        row.OutputArg = string.Empty;
    }

    private void BuildModuleTabs()
    {
        ModuleTabs.Clear();
        foreach (var factory in _app.UiFactories)
        {
            ModuleTabs.Add(new ModuleTabItem(
                factory.ModuleId,
                factory.ModuleId.ToUpperInvariant(),
                factory.CreateSettingsView(_app.UiContext),
                factory.CreateDiagnosticsView(_app.UiContext)));
        }
    }

    private void BuildOverlayRows()
    {
        OverlayRows.Clear();
        foreach (var widget in _overlayManager.Widgets)
        {
            var layout = _overlayManager.GetLayout(widget.Id);
            OverlayRows.Add(new OverlayRowViewModel(
                widget.Id,
                widget.DisplayName,
                layout,
                row =>
                {
                    _overlayManager.UpdateWidgetLayout(row.WidgetId, row.ToLayout());
                    NotificationBanner = $"Updated overlay '{row.DisplayName}'.";
                }));
        }
    }

    private static string ExtractGroup(string id)
    {
        var dot = id.IndexOf('.');
        return dot > 0 ? id[..dot] : "core";
    }

    private static string FormatInputBinding(InputBinding binding) => binding switch
    {
        KeyInputBinding kb => $"Key {KeyNameHelper.FormatKey(kb.ScanCode, kb.Extended)}",
        DirectInputButtonBinding db => $"DI Btn {db.Button} ({db.DeviceId[..Math.Min(8, db.DeviceId.Length)]})",
        DirectInputAxisBinding da => $"DI Axis {da.Axis} ({da.DeviceId[..Math.Min(8, da.DeviceId.Length)]})",
        _ => binding.ToString() ?? string.Empty
    };

    private static (string Kind, string Arg) DescribeOutputBinding(OutputBinding? binding) => binding switch
    {
        KeyOutput k => ("Key", KeyNameHelper.FormatKey(k.ScanCode, k.Extended)),
        VJoyButtonOutput b => ("VJoyButton", $"{b.Device}:{b.Button}"),
        VJoyAxisOutput a => ("VJoyAxis", $"{a.Device}:{a.Axis}"),
        _ => ("Unbound", string.Empty)
    };

    private static bool TryParseOutputBinding(string kind, string arg, out OutputBinding? binding)
    {
        binding = null;
        if (string.Equals(kind, "Unbound", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(kind, "Key", StringComparison.OrdinalIgnoreCase))
        {
            var trimmed = arg.Trim();
            var parenIdx = trimmed.IndexOf('(');
            if (parenIdx > 0)
            {
                trimmed = trimmed[..parenIdx].Trim();
            }

            var ok = trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? ushort.TryParse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var sc)
                : ushort.TryParse(trimmed, CultureInfo.InvariantCulture, out sc);
            if (ok)
            {
                binding = new KeyOutput(sc);
                return true;
            }

            return false;
        }

        if (string.Equals(kind, "VJoyButton", StringComparison.OrdinalIgnoreCase))
        {
            var parts = arg.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && uint.TryParse(parts[0], out var dev) && uint.TryParse(parts[1], out var btn))
            {
                binding = new VJoyButtonOutput(dev, btn);
                return true;
            }

            return false;
        }

        if (string.Equals(kind, "VJoyAxis", StringComparison.OrdinalIgnoreCase))
        {
            var parts = arg.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && uint.TryParse(parts[0], out var dev) && int.TryParse(parts[1], out var axis))
            {
                binding = new VJoyAxisOutput(dev, axis);
                return true;
            }

            return false;
        }

        return false;
    }
}
