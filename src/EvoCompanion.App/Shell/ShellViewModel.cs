using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.App.Overlay;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Blinker;
using EvoCompanion.Modules.Blinker.Logic;
using EvoCompanion.Modules.Ffb;
using EvoCompanion.Modules.Ffb.Logic;
using EvoCompanion.Modules.Tcu;
using EvoCompanion.Modules.Tcu.Logic;
using EvoCompanion.Modules.Tcu.UI;
using EvoCompanion.Telemetry.Mock.Scenarios;

namespace EvoCompanion.App.Shell;

public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private static readonly SolidColorBrush LiveGreenBrush = new(Color.FromRgb(0x3B, 0xD6, 0x71));
    private static readonly SolidColorBrush WarnAmberBrush = new(Color.FromRgb(0xF5, 0xA6, 0x23));
    private static readonly SolidColorBrush DangerRedBrush = new(Color.FromRgb(0xE1, 0x06, 0x00));
    private static readonly SolidColorBrush MutedSlateBrush = new(Color.FromRgb(0x73, 0x7D, 0x8F));
    private static readonly SolidColorBrush NeutralBtnBrush = new(Color.FromRgb(0x1A, 0x1F, 0x29));
    private static readonly SolidColorBrush NeutralBorderBrush = new(Color.FromRgb(0x2C, 0x32, 0x40));
    private static readonly SolidColorBrush WhiteBrush = new(Color.FromRgb(0xFF, 0xFF, 0xFF));

    private readonly Bootstrapper _app;
    private readonly OverlayManager _overlayManager;
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _learnTimeoutTimer;
    private readonly List<NotificationMessage> _notifBuffer = new(32);

    private BindingRowViewModel? _learningRow;
    private ActionBindingRowViewModel? _learningActionRow;
    private long _lastLogVersion = -1;
    private int _readinessTickCounter;

    public ShellViewModel(Bootstrapper app)
    {
        _app = app ?? throw new ArgumentNullException(nameof(app));
        _overlayManager = new OverlayManager(_app);
        FirstRunWizard = new FirstRunWizardViewModel(
            _app,
            msg => NotificationBanner = msg,
            filter =>
            {
                SelectedBindingsFilter = filter;
                SelectedNav = "bindings";
            });

        _selectedTelemetrySource = _app.AppSettings.TelemetrySource;
        _selectedMockScenario = _app.AppSettings.MockScenario;
        _masterEnabled = _app.DispatcherService.MasterEnabled;
        _hideOverlaysWhenGameNotRunning = _app.AppSettings.HideOverlaysWhenGameNotRunning;
        _onlyShowOverlaysWhenLive = _app.AppSettings.OnlyShowOverlaysWhenLive;
        _autoHideBlinkerOverlayWhenOff = _app.AppSettings.AutoHideBlinkerOverlayWhenOff;

        _overlayManager.WidgetPositionChanged += OnOverlayWidgetPositionChanged;

        TelemetrySources = [TelemetrySourceKind.AcEvo, TelemetrySourceKind.Mock];
        MockScenarios = ScenarioCatalog.Names;

        BuildBindingRows();
        BuildModuleTabs();
        BuildOverlayRows();
        ApplyBindingsFilter();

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
    public ObservableCollection<BindingRowViewModel> FilteredInputBindingRows { get; } = [];
    public ObservableCollection<ActionBindingRowViewModel> FilteredActionBindingRows { get; } = [];
    public ObservableCollection<ModuleTabItem> ModuleTabs { get; } = [];
    public ObservableCollection<OverlayRowViewModel> OverlayRows { get; } = [];

    public ModuleTabItem? TcuModuleItem { get; private set; }
    public ModuleTabItem? BlinkerModuleItem { get; private set; }
    public ModuleTabItem? FfbModuleItem { get; private set; }

    // Navigation & sub-views
    [ObservableProperty] private string _selectedNav = "dashboard";
    [ObservableProperty] private bool _isModuleSettingsView = true;
    [ObservableProperty] private bool _isSetupGuideView = true;
    [ObservableProperty] private string _selectedBindingsFilter = "Essentials";

    public bool IsDashboardSelected => SelectedNav == "dashboard";
    public bool IsTelemetrySelected => SelectedNav == "telemetry";
    public bool IsTcuSelected => SelectedNav == "tcu";
    public bool IsBlinkerSelected => SelectedNav == "blinker";
    public bool IsFfbSelected => SelectedNav == "ffb";
    public bool IsBindingsSelected => SelectedNav == "bindings";
    public bool IsOverlaysSelected => SelectedNav == "overlays";
    public bool IsSetupSelected => SelectedNav == "setup";
    public bool IsModuleDiagnosticsView => !IsModuleSettingsView;
    public bool IsSetupLogsView => !IsSetupGuideView;

    public bool IsFilterEssentials => SelectedBindingsFilter == "Essentials";
    public bool IsFilterTcu => SelectedBindingsFilter == "TCU";
    public bool IsFilterBlinker => SelectedBindingsFilter == "Blinker";
    public bool IsFilterFfb => SelectedBindingsFilter == "FFB";
    public bool IsFilterHShifter => SelectedBindingsFilter == "H-Shifter";
    public bool IsFilterCore => SelectedBindingsFilter == "Core";
    public bool IsFilterAll => SelectedBindingsFilter == "All";

    // Persistent Top Bar state
    [ObservableProperty] private string _connectionBadgeText = "WAITING";
    [ObservableProperty] private Brush _connectionBadgeBrush = MutedSlateBrush;
    [ObservableProperty] private bool _outputsActive = true;
    [ObservableProperty] private string _outputsButtonText = "Outputs Active";
    [ObservableProperty] private Brush _outputsDotBrush = LiveGreenBrush;
    [ObservableProperty] private Brush _outputsButtonBg = NeutralBtnBrush;
    [ObservableProperty] private Brush _outputsButtonBorder = NeutralBorderBrush;
    [ObservableProperty] private bool _killSwitchEngaged;
    [ObservableProperty] private string _killSwitchButtonText = "Kill Switch";
    [ObservableProperty] private Brush _killSwitchButtonBg = NeutralBtnBrush;
    [ObservableProperty] private Brush _killSwitchButtonBorder = NeutralBorderBrush;
    [ObservableProperty] private string _configDirPath = string.Empty;

    // Dashboard Live Module Status
    [ObservableProperty] private string _tcuLiveBadgeText = "--";
    [ObservableProperty] private string _tcuLiveDetailText = "Suspended";
    [ObservableProperty] private string _blinkerLiveBadgeText = "OFF";
    [ObservableProperty] private string _blinkerLiveDetailText = "Idle";
    [ObservableProperty] private string _ffbLiveBadgeText = "0% Peak";
    [ObservableProperty] private string _ffbLiveDetailText = "Gain 100%";

    [ObservableProperty] private bool _hideOverlaysWhenGameNotRunning = true;
    [ObservableProperty] private bool _onlyShowOverlaysWhenLive = true;
    [ObservableProperty] private bool _autoHideBlinkerOverlayWhenOff;
    [ObservableProperty] private bool _editOverlayLayoutMode;
    [ObservableProperty] private bool _snapOverlaysToGrid = true;

    [ObservableProperty] private TelemetrySourceKind _selectedTelemetrySource;
    [ObservableProperty] private string _selectedMockScenario;

    // Dashboard properties
    [ObservableProperty] private string _sourceStatus = "Waiting";
    [ObservableProperty] private string _gameStatusText = "NotRunning";
    [ObservableProperty] private string _currentCar = "No active car";
    [ObservableProperty] private string _tickStats = "0.0 Hz / 0.00 ms";
    [ObservableProperty] private long _droppedActions;
    [ObservableProperty] private string _vJoyStatus = "Checking...";
    [ObservableProperty] private bool _masterEnabled;
    [ObservableProperty] private string _killSwitchStatus = "Disengaged";
    [ObservableProperty] private string _notificationBanner = string.Empty;

    public bool HasNotification => !string.IsNullOrWhiteSpace(NotificationBanner);

    // Telemetry page properties (visual bars + tabular numerals)
    [ObservableProperty] private string _gearText = "N";
    [ObservableProperty] private string _rpmText = "0 / 0";
    [ObservableProperty] private double _rpmPercent;
    [ObservableProperty] private string _speedText = "0.0";
    [ObservableProperty] private double _throttlePercent;
    [ObservableProperty] private double _brakePercent;
    [ObservableProperty] private double _clutchPercent;
    [ObservableProperty] private string _throttlePctText = "0%";
    [ObservableProperty] private string _brakePctText = "0%";
    [ObservableProperty] private string _clutchPctText = "0%";
    [ObservableProperty] private double _steerBarPercent = 50.0;
    [ObservableProperty] private string _steerAngleText = "0.0°";
    [ObservableProperty] private string _latGText = "0.00 g";
    [ObservableProperty] private string _longGText = "0.00 g";
    [ObservableProperty] private double _ffbPercent;
    [ObservableProperty] private string _pedalsText = "Thr 0.00 | Brk 0.00 | Clt 0.00";
    [ObservableProperty] private string _steerGText = "Steer 0.0 deg | LatG 0.00 | LongG 0.00";
    [ObservableProperty] private string _ffbText = "0.000";
    [ObservableProperty] private string _flagsText = "ABS=False TC=False Pit=False Fresh=False";
    [ObservableProperty] private string _indicatorsText = "Off";
    [ObservableProperty] private string _driveModeText = "—";

    // Log page
    [ObservableProperty] private string _logText = string.Empty;

    partial void OnNotificationBannerChanged(string value) => OnPropertyChanged(nameof(HasNotification));

    partial void OnSelectedNavChanged(string value)
    {
        OnPropertyChanged(nameof(IsDashboardSelected));
        OnPropertyChanged(nameof(IsTelemetrySelected));
        OnPropertyChanged(nameof(IsTcuSelected));
        OnPropertyChanged(nameof(IsBlinkerSelected));
        OnPropertyChanged(nameof(IsFfbSelected));
        OnPropertyChanged(nameof(IsBindingsSelected));
        OnPropertyChanged(nameof(IsOverlaysSelected));
        OnPropertyChanged(nameof(IsSetupSelected));
        if (string.Equals(value, "setup", StringComparison.Ordinal))
        {
            FirstRunWizard.RefreshReadiness();
        }
    }

    partial void OnIsModuleSettingsViewChanged(bool value) => OnPropertyChanged(nameof(IsModuleDiagnosticsView));
    partial void OnIsSetupGuideViewChanged(bool value) => OnPropertyChanged(nameof(IsSetupLogsView));

    partial void OnSelectedBindingsFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsFilterEssentials));
        OnPropertyChanged(nameof(IsFilterTcu));
        OnPropertyChanged(nameof(IsFilterBlinker));
        OnPropertyChanged(nameof(IsFilterFfb));
        OnPropertyChanged(nameof(IsFilterHShifter));
        OnPropertyChanged(nameof(IsFilterCore));
        OnPropertyChanged(nameof(IsFilterAll));
        ApplyBindingsFilter();
    }

    [RelayCommand]
    private void SelectNav(string page)
    {
        if (!string.IsNullOrWhiteSpace(page))
        {
            SelectedNav = page;
        }
    }

    [RelayCommand]
    private void SelectModuleSubView(string subView)
    {
        IsModuleSettingsView = !string.Equals(subView, "diagnostics", StringComparison.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private void SelectSetupSubView(string subView)
    {
        IsSetupGuideView = !string.Equals(subView, "logs", StringComparison.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private void ResetOverlayLayouts()
    {
        _overlayManager.ResetAllLayouts();
        EditOverlayLayoutMode = _overlayManager.IsEditLayoutMode;
        SnapOverlaysToGrid = _overlayManager.SnapToGrid;
        HideOverlaysWhenGameNotRunning = _app.AppSettings.HideOverlaysWhenGameNotRunning;
        OnlyShowOverlaysWhenLive = _app.AppSettings.OnlyShowOverlaysWhenLive;
        AutoHideBlinkerOverlayWhenOff = _app.AppSettings.AutoHideBlinkerOverlayWhenOff;
        BuildOverlayRows();
        NotificationBanner = "Overlay layouts reset to defaults.";
    }

    [RelayCommand]
    private void ToggleOutputsSafety()
    {
        if (_app.DispatcherService.MasterEnabled && !_app.DispatcherService.KillSwitchEngaged)
        {
            _app.DispatcherService.EngageKillSwitch();
            _app.DispatcherService.ReleaseAll();
        }
        else
        {
            _app.DispatcherService.MasterEnabled = true;
            _app.DispatcherService.DisengageKillSwitch();
        }
    }

    [RelayCommand]
    private void SelectBindingsFilter(string filter)
    {
        if (!string.IsNullOrWhiteSpace(filter))
        {
            SelectedBindingsFilter = filter;
        }
    }

    [RelayCommand]
    private void OpenConfigFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", _app.ConfigStore.RootDir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            NotificationBanner = $"Could not open config folder: {ex.Message}";
        }
    }

    [RelayCommand]
    private void CopyLog()
    {
        try
        {
            Clipboard.SetText(LogText ?? string.Empty);
            NotificationBanner = "Copied diagnostic log to clipboard.";
        }
        catch (Exception ex)
        {
            NotificationBanner = $"Could not copy log: {ex.Message}";
        }
    }

    partial void OnMasterEnabledChanged(bool value)
    {
        _app.DispatcherService.MasterEnabled = value;
    }

    partial void OnHideOverlaysWhenGameNotRunningChanged(bool value)
    {
        _overlayManager.SetHideWhenGameNotRunning(value);
    }

    partial void OnOnlyShowOverlaysWhenLiveChanged(bool value)
    {
        _overlayManager.SetOnlyShowWhenLive(value);
    }

    partial void OnAutoHideBlinkerOverlayWhenOffChanged(bool value)
    {
        _overlayManager.SetAutoHideBlinkerWhenOff(value);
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
        _overlayManager.WidgetPositionChanged -= OnOverlayWidgetPositionChanged;
        _refreshTimer.Stop();
        _learnTimeoutTimer.Stop();
        _app.InputService.CancelLearn();
        _overlayManager.Dispose();
    }

    private void OnOverlayWidgetPositionChanged(string widgetId, double left, double top)
    {
        foreach (var row in OverlayRows)
        {
            if (string.Equals(row.WidgetId, widgetId, StringComparison.Ordinal))
            {
                row.SyncPositionFromDrag(left, top);
                break;
            }
        }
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

        CurrentCar = session is null ? "No active car" : session.CarDisplayName;
        ConfigDirPath = _app.ConfigStore.RootDir;
        if ((_readinessTickCounter & 0xF) == 0)
        {
            TickStats = $"{_app.ModuleThreadService.ActualHz:F1} Hz · max {_app.ModuleThreadService.MaxTickMs:F2} ms";
        }

        var ks = _app.DispatcherService.KillSwitchEngaged;
        var active = _app.DispatcherService.MasterEnabled && !ks;
        OutputsActive = active;
        OutputsButtonText = active ? "Outputs Active" : "OUTPUTS PAUSED";
        OutputsDotBrush = active ? LiveGreenBrush : WhiteBrush;
        OutputsButtonBg = active ? NeutralBtnBrush : DangerRedBrush;
        OutputsButtonBorder = active ? NeutralBorderBrush : DangerRedBrush;

        KillSwitchEngaged = ks;

        if (frame.Status == GameStatus.Live && frame.IsFresh)
        {
            ConnectionBadgeText = "AC EVO LIVE";
            ConnectionBadgeBrush = LiveGreenBrush;
        }
        else if (frame.Status is GameStatus.Paused or GameStatus.Menu or GameStatus.Replay)
        {
            ConnectionBadgeText = frame.Status.ToString().ToUpperInvariant();
            ConnectionBadgeBrush = WarnAmberBrush;
        }
        else
        {
            ConnectionBadgeText = _app.TelemetryService.State == TelemetrySourceState.Connected ? "CONNECTED" : "WAITING";
            ConnectionBadgeBrush = MutedSlateBrush;
        }

        if (MasterEnabled != _app.DispatcherService.MasterEnabled)
        {
            MasterEnabled = _app.DispatcherService.MasterEnabled;
        }

        if (IsDashboardSelected || IsTelemetrySelected)
        {
            IndicatorsText = frame.Indicators?.ToString() ?? "Not exposed";
            DriveModeText = !string.IsNullOrWhiteSpace(frame.PerformanceModeName)
                ? $"{frame.PerformanceModeName} ({frame.PerformanceModeIndex}/{frame.PerformanceModeMax})"
                : "—";
        }

        if (IsTelemetrySelected)
        {
            GearText = frame.Gear switch
            {
                -1 => "R",
                0 => "N",
                _ => frame.Gear.ToString(CultureInfo.InvariantCulture)
            };
            RpmText = $"{frame.Rpm:F0} / {frame.MaxRpm:F0}";
            RpmPercent = frame.MaxRpm > 1f ? Math.Clamp((frame.Rpm / frame.MaxRpm) * 100.0, 0.0, 100.0) : 0.0;
            SpeedText = $"{frame.SpeedKmh:F1}";
            ThrottlePercent = Math.Clamp(frame.Throttle * 100.0, 0.0, 100.0);
            BrakePercent = Math.Clamp(frame.Brake * 100.0, 0.0, 100.0);
            ClutchPercent = Math.Clamp(frame.Clutch * 100.0, 0.0, 100.0);
            ThrottlePctText = $"{ThrottlePercent:F0}%";
            BrakePctText = $"{BrakePercent:F0}%";
            ClutchPctText = $"{ClutchPercent:F0}%";
            SteerBarPercent = Math.Clamp((frame.SteerNormalized + 1.0) * 50.0, 0.0, 100.0);
            SteerAngleText = frame.SteerDegrees.HasValue ? $"{frame.SteerDegrees.Value:+0.0;-0.0;0.0}°" : $"{frame.SteerNormalized:+0.00;-0.00;0.00}";
            LatGText = $"{frame.LatG:+0.00;-0.00;0.00} g";
            LongGText = $"{frame.LongG:+0.00;-0.00;0.00} g";
            FfbPercent = Math.Clamp(MathF.Abs(frame.FinalFf) * 100.0, 0.0, 100.0);
            PedalsText = $"Thr {frame.Throttle:F2} | Brk {frame.Brake:F2} | Clt {frame.Clutch:F2}";
            var steerStr = frame.SteerDegrees.HasValue ? $"{frame.SteerDegrees.Value:F1} deg" : $"{frame.SteerNormalized:F2} norm";
            SteerGText = $"Steer {steerStr} | LatG {frame.LatG:F2} | LongG {frame.LongG:F2}";
            FfbText = $"{frame.FinalFf:F3}";
            FlagsText = $"ABS={(frame.AbsActive ? "ON" : "Off")}  ·  TC={(frame.TcActive ? "ON" : "Off")}  ·  Pit={(frame.InPit ? "Yes" : "No")}  ·  Fresh={(frame.IsFresh ? "Yes" : "No")}";
        }

        _notifBuffer.Clear();
        if (_app.DiagnosticsHub.DrainNotifications(_notifBuffer) > 0)
        {
            var latest = _notifBuffer[^1];
            NotificationBanner = $"[{latest.Level}] ({latest.ModuleId}) {latest.Text}";
        }

        if (IsSetupSelected && IsSetupLogsView)
        {
            var logVersion = _app.LogSink.Version;
            if (logVersion != _lastLogVersion)
            {
                _lastLogVersion = logVersion;
                var lines = _app.LogSink.Snapshot();
                LogText = string.Join(Environment.NewLine, lines);
            }
        }

        var blinkerIsOff = true;
        if (_app.DiagnosticsHub.TryGet<BlinkerDiagnostics>(BlinkerModule.ModuleId, out var blkDiag) && blkDiag is not null)
        {
            blinkerIsOff = blkDiag.State == BlinkerState.Off &&
                           blkDiag.TrackedState == IndicatorState.Off &&
                           blkDiag.Direction == BlinkerDirection.None;
            if (IsDashboardSelected)
            {
                BlinkerLiveBadgeText = blkDiag.State == BlinkerState.Hazard
                    ? "HAZARD"
                    : blkDiag.Direction == BlinkerDirection.None
                        ? "OFF"
                        : $"{blkDiag.Direction.ToString().ToUpperInvariant()} · {blkDiag.State.ToString().ToUpperInvariant()}";
                BlinkerLiveDetailText = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{blkDiag.TrackingSource} · Arm {blkDiag.ArmThresholdDeg:F0}° / Ret {blkDiag.ReturnThresholdDeg:F0}°");
            }
        }

        if (IsDashboardSelected)
        {
            SourceStatus = $"{_app.TelemetryService.SourceName} — {_app.TelemetryService.State}";
            GameStatusText = frame.IsFresh ? $"{frame.Status} (Fresh)" : $"{frame.Status} (Stale)";
            DroppedActions = _app.DispatcherService.DroppedCount;
            VJoyStatus = _app.DispatcherService.IsVJoyAvailable ? "Available" : "Not Installed (optional)";
            KillSwitchStatus = active ? "Active" : "PAUSED (All Released)";
            KillSwitchButtonText = ks ? "KILL SWITCH ACTIVE" : "Kill Switch";
            KillSwitchButtonBg = ks ? DangerRedBrush : NeutralBtnBrush;
            KillSwitchButtonBorder = ks ? DangerRedBrush : NeutralBorderBrush;

            if (_app.DiagnosticsHub.TryGet<TcuDiagnostics>(TcuModule.ModuleId, out var tcuDiag) && tcuDiag is not null)
            {
                TcuLiveBadgeText = $"{TcuViewModel.FormatGearBadge(tcuDiag)} · {TcuViewModel.FormatOverlaySubText(tcuDiag)}";
                TcuLiveDetailText = string.Create(CultureInfo.InvariantCulture, $"{tcuDiag.State} · {tcuDiag.ShiftCount} shifts");
            }

            if (_app.DiagnosticsHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var ffbDiag) && ffbDiag is not null)
            {
                FfbLiveBadgeText = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Peak {ffbDiag.PeakHold * 100f:F0}% · Clip {ffbDiag.ClipFrac5s * 100f:F1}%");
                FfbLiveDetailText = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Gain {ffbDiag.CurrentGainPct:F0}% · Auto-Adjust: {ffbDiag.NudgerState}");
            }
        }

        _readinessTickCounter++;
        if (IsSetupSelected && (_readinessTickCounter % 15 == 0))
        {
            FirstRunWizard.RefreshReadiness();
        }

        _overlayManager.Refresh(frame.Status, !active, blinkerIsOff);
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
            : "Unbound";
        return new BindingRowViewModel(group, def, summary, StartLearningInput, ClearInputBinding);
    }

    private void StartLearningInput(BindingRowViewModel row)
    {
        if (ReferenceEquals(_learningRow, row))
        {
            CancelLearning("Binding cancelled.");
            return;
        }

        CancelLearning(null);
        _learningRow = row;
        row.IsLearning = true;
        row.BindingSummary = "Press button/key (hold 2+ for combo, release to save)...";
        _learnTimeoutTimer.Start();

        _app.InputService.BeginLearn(
            learned =>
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
                    FirstRunWizard.RefreshReadiness();
                    NotificationBanner = $"Bound '{target.DisplayName}' to {target.BindingSummary}.";
                });
            },
            allowCombos: true,
            onProgress: parts =>
            {
                if (parts.Count == 0)
                {
                    return;
                }

                var preview = FormatComboParts(parts);
                var hint = parts.Count == 1
                    ? $"Holding: {preview} + ... (release to save)"
                    : $"Holding: {preview} (release to save)";

                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    if (_learningRow is not null && _learningRow.IsLearning)
                    {
                        _learningRow.BindingSummary = hint;
                    }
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
                FirstRunWizard.RefreshReadiness();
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
                : "Unbound";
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
        row.BindingSummary = "Unbound";
        FirstRunWizard.RefreshReadiness();
    }

    private void ApplyActionBinding(ActionBindingRowViewModel row)
    {
        if (!TryParseOutputBinding(row.OutputKind, row.OutputArg, out var binding))
        {
            NotificationBanner = $"Invalid output '{row.OutputKind} {row.OutputArg}'. Use e.g. vJoy '1:1'.";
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
        row.IsEditingVJoy = false;
        FirstRunWizard.RefreshReadiness();
        NotificationBanner = $"Updated '{row.DisplayName}'.";
    }

    private void ClearActionBinding(ActionBindingRowViewModel row)
    {
        var updatedActions = new Dictionary<string, OutputBinding>(_app.Bindings.Actions, StringComparer.Ordinal);
        updatedActions.Remove(row.ActionId);
        _app.SaveBindings(_app.Bindings with { Actions = updatedActions });
        row.OutputKind = "Unbound";
        row.OutputArg = string.Empty;
        FirstRunWizard.RefreshReadiness();
    }

    private void BuildModuleTabs()
    {
        ModuleTabs.Clear();
        foreach (var factory in _app.UiFactories)
        {
            var item = new ModuleTabItem(
                factory.ModuleId,
                factory.ModuleId.ToUpperInvariant(),
                factory.CreateSettingsView(_app.UiContext),
                factory.CreateDiagnosticsView(_app.UiContext));
            ModuleTabs.Add(item);

            if (string.Equals(factory.ModuleId, "tcu", StringComparison.OrdinalIgnoreCase))
            {
                TcuModuleItem = item;
            }
            else if (string.Equals(factory.ModuleId, "blinker", StringComparison.OrdinalIgnoreCase))
            {
                BlinkerModuleItem = item;
            }
            else if (string.Equals(factory.ModuleId, "ffb", StringComparison.OrdinalIgnoreCase))
            {
                FfbModuleItem = item;
            }
        }
    }

    private void ApplyBindingsFilter()
    {
        FilteredInputBindingRows.Clear();
        foreach (var row in InputBindingRows)
        {
            if (MatchesBindingsFilter(row.ModuleGroup, row.InputId))
            {
                FilteredInputBindingRows.Add(row);
            }
        }

        FilteredActionBindingRows.Clear();
        foreach (var row in ActionBindingRows)
        {
            if (MatchesBindingsFilter(row.ModuleGroup, row.ActionId))
            {
                FilteredActionBindingRows.Add(row);
            }
        }
    }

    private bool MatchesBindingsFilter(string group, string id)
    {
        var isHShifter = id.StartsWith("tcu.gate_", StringComparison.Ordinal) ||
            id.StartsWith("tcu.slot_", StringComparison.Ordinal) ||
            string.Equals(id, "tcu.clutch_axis", StringComparison.Ordinal);

        return SelectedBindingsFilter switch
        {
            "All" => true,
            "H-Shifter" => isHShifter,
            "Core" => string.Equals(group, "core", StringComparison.OrdinalIgnoreCase),
            "TCU" => string.Equals(group, "tcu", StringComparison.OrdinalIgnoreCase) && !isHShifter,
            "Blinker" => string.Equals(group, "blinker", StringComparison.OrdinalIgnoreCase),
            "FFB" => string.Equals(group, "ffb", StringComparison.OrdinalIgnoreCase),
            _ => !isHShifter &&
                 !string.Equals(id, "core.master_toggle", StringComparison.Ordinal) &&
                 !string.Equals(id, "blinker.resync", StringComparison.Ordinal) &&
                 !string.Equals(id, "blinker.steer_axis", StringComparison.Ordinal)
        };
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
                (row, announce) =>
                {
                    _overlayManager.UpdateWidgetLayout(row.WidgetId, row.ToLayout());
                    if (announce)
                    {
                        NotificationBanner = $"Updated overlay '{row.DisplayName}'.";
                    }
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
        ComboInputBinding cb => FormatComboParts(cb.Parts),
        _ => binding.ToString() ?? string.Empty
    };

    private static string FormatComboParts(IReadOnlyList<InputBinding> parts)
    {
        if (parts is null || parts.Count == 0)
        {
            return "Unbound";
        }

        if (parts.Count == 1)
        {
            return FormatInputBinding(parts[0]);
        }

        // Compact format when all buttons belong to the same DirectInput device: "DI Btn 15 + Btn 13 (63d5d730)"
        if (parts[0] is DirectInputButtonBinding firstDi)
        {
            var sameDevice = true;
            for (var i = 1; i < parts.Count; i++)
            {
                if (parts[i] is not DirectInputButtonBinding other ||
                    !string.Equals(other.DeviceId, firstDi.DeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    sameDevice = false;
                    break;
                }
            }

            if (sameDevice)
            {
                var shortId = firstDi.DeviceId[..Math.Min(8, firstDi.DeviceId.Length)];
                var buttons = string.Join(" + ", parts.Select(p => $"Btn {((DirectInputButtonBinding)p).Button}"));
                return $"DI {buttons} ({shortId})";
            }
        }

        return string.Join(" + ", parts.Select(FormatInputBinding));
    }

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
