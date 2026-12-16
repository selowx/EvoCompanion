using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Modules.Tcu.Logic;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.Modules.Tcu.UI;

public sealed partial class TcuViewModel : ObservableObject, IDisposable
{
    private static readonly SolidColorBrush ComfortBrush = new(Color.FromRgb(0x38, 0xBD, 0xF8));
    private static readonly SolidColorBrush SportBrush = new(Color.FromRgb(0xF5, 0xA6, 0x23));
    private static readonly SolidColorBrush TrackBrush = new(Color.FromRgb(0xE1, 0x06, 0x00));
    private static readonly SolidColorBrush ManualBrush = new(Color.FromRgb(0xFA, 0xCC, 0x15));
    private static readonly SolidColorBrush NeutralBrush = new(Color.FromRgb(0xEC, 0xEF, 0xF4));
    private static readonly SolidColorBrush ReverseBrush = new(Color.FromRgb(0xFF, 0x4D, 0x4D));
    private static readonly SolidColorBrush RedlineBrush = new(Color.FromRgb(0xE1, 0x06, 0x00));
    private static readonly SolidColorBrush MutedBrush = new(Color.FromRgb(0x73, 0x7D, 0x8F));

    private static readonly HashSet<string> AutoSaveProperties = new(StringComparer.Ordinal)
    {
        nameof(SelectedMode), nameof(CarPolicy), nameof(AggressivenessPercent),
        nameof(OutputMode), nameof(HShifterMode), nameof(YieldResume),
        nameof(PrndNeutral), nameof(ManualTimeoutSeconds), nameof(PaddleHoldToAutoSeconds),
        nameof(ManualTempLimiterProtection), nameof(ManualTempAntiLugEnabled), nameof(ManualLockedAntiStallEnabled),
        nameof(SyncWithGameDriveMode), nameof(ReverseGameDriveModeOrder),
        nameof(AdaptiveModeEnabled), nameof(AdaptiveRelaxSeconds), nameof(CruiseDetectionEnabled),
        nameof(BothPaddlesCycleMode), nameof(SuspendInPit),
        nameof(AutoDriftDetectionEnabled), nameof(DriftMode), nameof(GradeCompensationEnabled), nameof(GatesBoundInGame), nameof(PulseMs),
        nameof(UpshiftCurveCsv), nameof(DownshiftCurveCsv)
    };

    private readonly IModuleUiContext _ctx;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _autoSaveTimer;
    private bool _isLoading;
    private string? _loadedCarId;

    public TcuViewModel(IModuleUiContext ctx)
    {
        _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
        Modes =
        [
            new(TcuMode.Comfort, "Comfort"),
            new(TcuMode.Sport, "Sport"),
            new(TcuMode.Track, "Track")
        ];
        CarPolicies =
        [
            new(CarTcuPolicy.AutoDetect, "Auto-detect road cars"),
            new(CarTcuPolicy.AlwaysEnable, "Always enable"),
            new(CarTcuPolicy.AlwaysDisable, "Always disable")
        ];
        OutputModes =
        [
            new(TcuOutputMode.Sequential, "Sequential (Shift Up / Down)"),
            new(TcuOutputMode.DirectSlot, "Direct Gear Slots (vJoy 1–8)")
        ];
        HShifterModes =
        [
            new(HShifterMode.Off, "Off"),
            new(HShifterMode.AutoYield, "Auto-Pause when Gate Used"),
            new(HShifterMode.Prnd, "PRND Selector")
        ];
        YieldResumeModes =
        [
            new(YieldResumeMode.AutoNeutral, "Resume in Neutral"),
            new(YieldResumeMode.Toggle, "Resume with Manual Toggle")
        ];
        PrndNeutralBehaviors =
        [
            new(PrndNeutralBehavior.HoldLast, "Hold Last Mode"),
            new(PrndNeutralBehavior.Neutral, "Shift to Neutral")
        ];

        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _autoSaveTimer.Tick += (_, _) =>
        {
            _autoSaveTimer.Stop();
            Save(SettingsScope.Global, isAuto: true);
        };

        LoadFromSettings();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += OnRefreshTick;
        _timer.Start();
    }

    public event Action<TcuDiagnostics>? DiagnosticsUpdated;

    public SelectOption<TcuMode>[] Modes { get; }
    public SelectOption<CarTcuPolicy>[] CarPolicies { get; }
    public SelectOption<TcuOutputMode>[] OutputModes { get; }
    public SelectOption<HShifterMode>[] HShifterModes { get; }
    public SelectOption<YieldResumeMode>[] YieldResumeModes { get; }
    public SelectOption<PrndNeutralBehavior>[] PrndNeutralBehaviors { get; }

    // Settings properties
    [ObservableProperty] private TcuMode _selectedMode = TcuMode.Comfort;
    [ObservableProperty] private CarTcuPolicy _carPolicy = CarTcuPolicy.AutoDetect;
    [ObservableProperty] private double _aggressivenessPercent;
    [ObservableProperty] private string _aggressivenessPreviewText = "0%: 30% · 50%: 48% · 100%: 88% RPM (0%)";
    [ObservableProperty] private string _carPolicyStatusText = "Waiting for vehicle";
    [ObservableProperty] private TcuOutputMode _outputMode = TcuOutputMode.Sequential;
    [ObservableProperty] private HShifterMode _hShifterMode = HShifterMode.Off;
    [ObservableProperty] private YieldResumeMode _yieldResume = YieldResumeMode.AutoNeutral;
    [ObservableProperty] private PrndNeutralBehavior _prndNeutral = PrndNeutralBehavior.HoldLast;
    [ObservableProperty] private double _manualTimeoutSeconds = 8.0;
    [ObservableProperty] private double _paddleHoldToAutoSeconds = 1.5;
    [ObservableProperty] private bool _manualTempLimiterProtection;
    [ObservableProperty] private bool _manualTempAntiLugEnabled = true;
    [ObservableProperty] private bool _manualLockedAntiStallEnabled;
    [ObservableProperty] private bool _syncWithGameDriveMode = true;
    [ObservableProperty] private bool _reverseGameDriveModeOrder;
    [ObservableProperty] private bool _adaptiveModeEnabled;
    [ObservableProperty] private double _adaptiveRelaxSeconds = 15.0;
    [ObservableProperty] private bool _cruiseDetectionEnabled = true;
    [ObservableProperty] private bool _bothPaddlesCycleMode;
    [ObservableProperty] private bool _suspendInPit = true;
    [ObservableProperty] private bool _autoDriftDetectionEnabled = true;
    [ObservableProperty] private bool _driftMode;
    [ObservableProperty] private bool _gradeCompensationEnabled = true;
    [ObservableProperty] private bool _gatesBoundInGame;
    [ObservableProperty] private int _pulseMs = 40;
    [ObservableProperty] private string _upshiftCurveCsv = "0.30, 0.36, 0.48, 0.65, 0.88";
    [ObservableProperty] private string _downshiftCurveCsv = "0.18, 0.22, 0.30, 0.36, 0.46";
    [ObservableProperty] private string _bindingConflictWarning = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _hasActiveCar;
    [ObservableProperty] private string _saveForCarTooltip = "Drive a car in AC EVO to save a per-car override.";

    // Diagnostics properties
    [ObservableProperty] private string _stateText = "Suspended";
    [ObservableProperty] private string _overlaySubText = "READY";
    [ObservableProperty] private string _modeSelectorText = "Comfort / D";
    [ObservableProperty] private string _gearBadgeText = "--";
    [ObservableProperty] private Brush _gearBadgeBrush = ComfortBrush;
    [ObservableProperty] private double _rpmBarPercent;
    [ObservableProperty] private Brush _rpmBarBrush = ComfortBrush;
    [ObservableProperty] private double _manualCountdownPercent;
    [ObservableProperty] private bool _isManualCountdownVisible;
    [ObservableProperty] private string _rpmLoadText = "r=0.00 | L=0.00 | U=0.00 D=0.00";
    [ObservableProperty] private string _holdsText = "None";
    [ObservableProperty] private string _lastDecisionText = "None";
    [ObservableProperty] private string _learnedRatiosText = "(learning...)";
    [ObservableProperty] private int _shiftCount;

    partial void OnSelectedModeChanged(TcuMode value) => RefreshCurveStringsForMode(value);
    partial void OnAggressivenessPercentChanged(double value) => UpdateAggressivenessPreview();
    partial void OnUpshiftCurveCsvChanged(string value) => UpdateAggressivenessPreview();
    partial void OnDownshiftCurveCsvChanged(string value) => UpdateAggressivenessPreview();
    partial void OnHShifterModeChanged(HShifterMode value) => UpdateBindingConflictWarning();
    partial void OnOutputModeChanged(TcuOutputMode value) => UpdateBindingConflictWarning();
    partial void OnGatesBoundInGameChanged(bool value) => UpdateBindingConflictWarning();

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_isLoading && e.PropertyName is not null && AutoSaveProperties.Contains(e.PropertyName))
        {
            _autoSaveTimer.Stop();
            _autoSaveTimer.Start();
        }
    }

    [RelayCommand]
    private void SaveForCurrentCar() => Save(SettingsScope.CurrentCar, isAuto: false);

    [RelayCommand]
    private void ResetDefaults()
    {
        var globalCurrent = _ctx.GetSettings<TcuSettings>(TcuModule.ModuleId, SettingsScope.Global);
        var globalDefaults = new TcuSettings { LearnedRatios = globalCurrent.LearnedRatios };
        _ctx.SaveSettings(TcuModule.ModuleId, globalDefaults, SettingsScope.Global);

        if (_ctx.CurrentSession is not null)
        {
            var carCurrent = _ctx.GetSettings<TcuSettings>(TcuModule.ModuleId, SettingsScope.CurrentCar);
            var carDefaults = new TcuSettings { LearnedRatios = carCurrent.LearnedRatios };
            _ctx.SaveSettings(TcuModule.ModuleId, carDefaults, SettingsScope.CurrentCar);
        }

        LoadFromSettings();
        StatusMessage = "Defaults restored.";
    }

    public void Dispose()
    {
        _timer.Stop();
        _autoSaveTimer.Stop();
    }

    private void LoadFromSettings()
    {
        _isLoading = true;
        try
        {
            var s = _ctx.GetSettings<TcuSettings>(TcuModule.ModuleId);
            SelectedMode = s.Mode;
            CarPolicy = s.CarPolicy;
            OutputMode = s.OutputMode;
            HShifterMode = s.HShifterMode;
            YieldResume = s.YieldResume;
            PrndNeutral = s.PrndNeutral;
            ManualTimeoutSeconds = s.ManualTimeoutSeconds;
            PaddleHoldToAutoSeconds = s.PaddleHoldToAutoSeconds;
            ManualTempLimiterProtection = s.ManualTempLimiterProtection;
            ManualTempAntiLugEnabled = s.ManualTempAntiLugEnabled;
            ManualLockedAntiStallEnabled = s.ManualLockedAntiStallEnabled;
            SyncWithGameDriveMode = s.SyncWithGameDriveMode;
            ReverseGameDriveModeOrder = s.ReverseGameDriveModeOrder;
            AdaptiveModeEnabled = s.AdaptiveModeEnabled;
            AdaptiveRelaxSeconds = s.AdaptiveRelaxSeconds;
            CruiseDetectionEnabled = s.CruiseDetectionEnabled;
            BothPaddlesCycleMode = s.BothPaddlesCycleMode;
            SuspendInPit = s.SuspendInPit;
            AutoDriftDetectionEnabled = s.AutoDriftDetectionEnabled;
            DriftMode = s.DriftMode;
            GradeCompensationEnabled = s.GradeCompensationEnabled;
            GatesBoundInGame = s.GatesBoundInGame;
            PulseMs = s.PulseMs;
            RefreshCurveStringsForMode(s.Mode);
            UpdateBindingConflictWarning();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void RefreshCurveStringsForMode(TcuMode mode)
    {
        var wasLoading = _isLoading;
        _isLoading = true;
        try
        {
            var s = _ctx.GetSettings<TcuSettings>(TcuModule.ModuleId);
            var p = s.GetProfile(mode);
            UpshiftCurveCsv = string.Join(", ", p.UpshiftRpmRatio.Select(v => v.ToString("0.00", CultureInfo.InvariantCulture)));
            DownshiftCurveCsv = string.Join(", ", p.DownshiftRpmRatio.Select(v => v.ToString("0.00", CultureInfo.InvariantCulture)));
            AggressivenessPercent = Math.Round(p.ClampedAggressiveness * 100.0, 1);
            UpdateAggressivenessPreview();
        }
        finally
        {
            _isLoading = wasLoading;
        }
    }

    private void Save(SettingsScope scope, bool isAuto)
    {
        if (!TryParseCurve5(UpshiftCurveCsv, out var uArr) || !TryParseCurve5(DownshiftCurveCsv, out var dArr))
        {
            StatusMessage = "Curves must contain 5 comma-separated numbers (0..1).";
            return;
        }

        // Enforce minimum 0.12 gap
        for (var i = 0; i < 5; i++)
        {
            uArr[i] = Math.Clamp(uArr[i], 0.15f, 0.99f);
            dArr[i] = Math.Clamp(dArr[i], 0.05f, Math.Max(0.05f, uArr[i] - ShiftCurves.MinGap));
        }

        var current = _ctx.GetSettings<TcuSettings>(TcuModule.ModuleId, scope);
        var modeProfile = current.GetProfile(SelectedMode) with
        {
            UpshiftRpmRatio = uArr,
            DownshiftRpmRatio = dArr,
            AggressivenessOffset = Math.Clamp((float)(AggressivenessPercent / 100.0), TcuModeProfile.MinAggressivenessOffset, TcuModeProfile.MaxAggressivenessOffset)
        };

        var updated = current with
        {
            Mode = SelectedMode,
            CarPolicy = CarPolicy,
            OutputMode = OutputMode,
            HShifterMode = HShifterMode,
            YieldResume = YieldResume,
            PrndNeutral = PrndNeutral,
            ManualTimeoutSeconds = Math.Clamp(ManualTimeoutSeconds, 1.0, 60.0),
            PaddleHoldToAutoSeconds = Math.Clamp(PaddleHoldToAutoSeconds, 0.0, 10.0),
            ManualAntiStallEnabled = ManualTempAntiLugEnabled,
            ManualTempLimiterProtection = ManualTempLimiterProtection,
            ManualTempAntiLugEnabled = ManualTempAntiLugEnabled,
            ManualLockedAntiStallEnabled = ManualLockedAntiStallEnabled,
            SyncWithGameDriveMode = SyncWithGameDriveMode,
            ReverseGameDriveModeOrder = ReverseGameDriveModeOrder,
            AdaptiveModeEnabled = AdaptiveModeEnabled,
            AdaptiveRelaxSeconds = Math.Clamp(AdaptiveRelaxSeconds, 3.0, 120.0),
            CruiseDetectionEnabled = CruiseDetectionEnabled,
            BothPaddlesCycleMode = BothPaddlesCycleMode,
            SuspendInPit = SuspendInPit,
            AutoDriftDetectionEnabled = AutoDriftDetectionEnabled,
            DriftMode = DriftMode,
            GradeCompensationEnabled = GradeCompensationEnabled,
            GatesBoundInGame = GatesBoundInGame,
            PulseMs = Math.Clamp(PulseMs, 20, 120),
            Comfort = SelectedMode == TcuMode.Comfort ? modeProfile : current.Comfort,
            Sport = SelectedMode == TcuMode.Sport ? modeProfile : current.Sport,
            Track = SelectedMode == TcuMode.Track ? modeProfile : current.Track
        };

        _ctx.SaveSettings(TcuModule.ModuleId, updated, scope);
        StatusMessage = isAuto ? "Saved." : "Saved for car.";
    }

    private void UpdateBindingConflictWarning()
    {
        var needsUnboundGates = HShifterMode == HShifterMode.Prnd || OutputMode == TcuOutputMode.DirectSlot;
        BindingConflictWarning = needsUnboundGates && GatesBoundInGame
            ? "WARNING: Physical H-shifter gates should NOT be bound directly in AC EVO when using PRND or Direct-Slot passthrough mode."
            : string.Empty;
    }

    private void OnRefreshTick(object? sender, EventArgs e)
    {
        var session = _ctx.CurrentSession;
        var currentCarId = session?.CarId;
        var hasCar = !string.IsNullOrWhiteSpace(currentCarId);
        if (HasActiveCar != hasCar)
        {
            HasActiveCar = hasCar;
        }

        var carLabel = !string.IsNullOrWhiteSpace(session?.CarDisplayName) ? session.CarDisplayName : currentCarId;
        var tooltip = hasCar
            ? $"Save custom TCU settings for {carLabel}."
            : "Drive a car in AC EVO to save a per-car override.";
        if (!string.Equals(SaveForCarTooltip, tooltip, StringComparison.Ordinal))
        {
            SaveForCarTooltip = tooltip;
        }

        if (!string.Equals(currentCarId, _loadedCarId, StringComparison.Ordinal) && !_autoSaveTimer.IsEnabled)
        {
            _loadedCarId = currentCarId;
            LoadFromSettings();
        }

        if (!_ctx.Diagnostics.TryGet<TcuDiagnostics>(TcuModule.ModuleId, out var diag) || diag is null)
        {
            return;
        }

        StateText = diag.State.ToString();
        ModeSelectorText = $"{diag.Mode} / {diag.Selector}";
        GearBadgeText = FormatGearBadge(diag);
        GearBadgeBrush = BrushForDiagnostics(diag);
        RpmBarPercent = Math.Clamp(diag.RpmRatio * 100.0, 0.0, 100.0);
        RpmBarBrush = diag.RpmRatio >= 0.92f ? RedlineBrush : GearBadgeBrush;
        var hasCountdown = diag.State == TcuState.ManualTemp && diag.ManualRemainingSec > 0.05 && diag.ManualTimeoutSec > 0.1;
        IsManualCountdownVisible = hasCountdown;
        ManualCountdownPercent = hasCountdown
            ? Math.Clamp((diag.ManualRemainingSec / diag.ManualTimeoutSec) * 100.0, 0.0, 100.0)
            : 0.0;
        OverlaySubText = FormatOverlaySubText(diag);
        RpmLoadText = $"r={diag.RpmRatio:F2} (eff {diag.EffectiveRpmRatio:F2}) | L={diag.Load:F2} | U={diag.UpThreshold:F2} D={diag.DownThreshold:F2}";
        HoldsText = diag.IsCruising
            ? (diag.ActiveHolds == TcuHoldFlags.None ? "Cruising" : $"{diag.ActiveHolds} | Cruising")
            : diag.ActiveHolds.ToString();
        CarPolicyStatusText = string.IsNullOrWhiteSpace(diag.CurrentCarName)
            ? "Waiting for vehicle"
            : diag.State == TcuState.DisabledForCar
                ? $"{diag.CurrentCarName} · Auto-Disabled"
                : $"{diag.CurrentCarName} · Active";
        LastDecisionText = $"{diag.LastDecision.Kind}x{diag.LastDecision.Steps} ({diag.LastDecision.Reason})";
        ShiftCount = diag.ShiftCount;
        LearnedRatiosText = diag.LearnedRatios.Count == 0
            ? "(learning...)"
            : string.Join("  ", diag.LearnedRatios.OrderBy(k => k.Key).Select(k => $"G{k.Key}:{k.Value.K:F1}{(k.Value.Valid ? "*" : "")}"));

        DiagnosticsUpdated?.Invoke(diag);
    }

    public static string FormatGearBadge(TcuDiagnostics diag)
    {
        if (diag.State == TcuState.Suspended)
        {
            return "--";
        }

        if (diag.State == TcuState.YieldH)
        {
            return "H";
        }

        if (diag.State == TcuState.DisabledForCar)
        {
            return diag.Gear > 0
                ? diag.Gear.ToString(CultureInfo.InvariantCulture)
                : diag.Gear == 0 ? "N" : "R";
        }

        // Neutral and Reverse always display cleanly as "N" and "R" (never "MN", "MR", "DN", "SR")
        if (diag.Gear == 0)
        {
            return "N";
        }

        if (diag.Gear < 0)
        {
            return "R";
        }

        var gStr = diag.Gear.ToString(CultureInfo.InvariantCulture);

        var prefix = diag.State is TcuState.ManualTemp or TcuState.ManualLocked
            ? "M"
            : diag.Mode switch
            {
                TcuMode.Sport => "S",
                TcuMode.Track => "T",
                _ => "D"
            };

        return $"{prefix}{gStr}";
    }

    public static string FormatOverlaySubText(TcuDiagnostics diag)
    {
        if (diag.State == TcuState.Suspended)
        {
            return "PAUSED";
        }

        if (diag.State == TcuState.YieldH)
        {
            return "H-GATE";
        }

        if (diag.State == TcuState.DisabledForCar)
        {
            return "CAR OFF";
        }

        if (diag.Gear == 0)
        {
            return "NEUTRAL";
        }

        if (diag.Gear < 0)
        {
            return "REVERSE";
        }

        if (diag.State is TcuState.ManualTemp or TcuState.ManualLocked)
        {
            if (diag.State == TcuState.ManualLocked)
            {
                return "MANUAL LOCK";
            }

            return diag.ManualRemainingSec > 0.1
                ? string.Create(CultureInfo.InvariantCulture, $"MANUAL · {Math.Ceiling(diag.ManualRemainingSec):F0}s")
                : "MANUAL";
        }

        var modeLabel = diag.Mode switch
        {
            TcuMode.Sport => "SPORT",
            TcuMode.Track => "TRACK",
            _ => "COMFORT"
        };

        return diag.IsCruising ? $"{modeLabel} · CRUISE" : modeLabel;
    }

    public static Brush BrushForDiagnostics(TcuDiagnostics diag)
    {
        if (diag.State is TcuState.Suspended or TcuState.YieldH or TcuState.DisabledForCar)
        {
            return MutedBrush;
        }

        if (diag.Gear == 0)
        {
            return NeutralBrush;
        }

        if (diag.Gear < 0)
        {
            return ReverseBrush;
        }

        if (diag.State is TcuState.ManualTemp or TcuState.ManualLocked)
        {
            return ManualBrush;
        }

        return diag.Mode switch
        {
            TcuMode.Sport => SportBrush,
            TcuMode.Track => TrackBrush,
            _ => ComfortBrush
        };
    }

    private static bool TryParseCurve5(string csv, out float[] values)
    {
        values = new float[5];
        var parts = (csv ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 5)
        {
            return false;
        }

        for (var i = 0; i < 5; i++)
        {
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
            {
                return false;
            }
        }

        return true;
    }

    private void UpdateAggressivenessPreview()
    {
        if (!TryParseCurve5(UpshiftCurveCsv, out var uArr) || !TryParseCurve5(DownshiftCurveCsv, out var dArr))
        {
            return;
        }

        var previewProfile = new TcuModeProfile
        {
            UpshiftRpmRatio = uArr,
            DownshiftRpmRatio = dArr,
            AggressivenessOffset = Math.Clamp((float)(AggressivenessPercent / 100.0), TcuModeProfile.MinAggressivenessOffset, TcuModeProfile.MaxAggressivenessOffset)
        };
        var (up, _) = previewProfile.ComputeEffectiveCurveArrays(0.98f);
        AggressivenessPreviewText = string.Create(
            CultureInfo.InvariantCulture,
            $"0%: {up[0] * 100f:F0}% · 50%: {up[2] * 100f:F0}% · 100%: {up[4] * 100f:F0}% RPM ({AggressivenessPercent:+0.#;-0.#;0}%)");
    }
}
