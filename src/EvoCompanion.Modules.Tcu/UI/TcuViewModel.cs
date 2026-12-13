using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Modules.Tcu.Logic;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.Modules.Tcu.UI;

public sealed partial class TcuViewModel : ObservableObject
{
    private static readonly SolidColorBrush ComfortBrush = new(Color.FromRgb(0x38, 0xBD, 0xF8));
    private static readonly SolidColorBrush SportBrush = new(Color.FromRgb(0xFF, 0x9F, 0x1C));
    private static readonly SolidColorBrush TrackBrush = new(Color.FromRgb(0xFF, 0x3B, 0x30));
    private static readonly SolidColorBrush ManualBrush = new(Color.FromRgb(0xFA, 0xCC, 0x15));
    private static readonly SolidColorBrush NeutralBrush = new(Color.FromRgb(0xE8, 0xEC, 0xF2));
    private static readonly SolidColorBrush ReverseBrush = new(Color.FromRgb(0xFF, 0x4D, 0x4D));
    private static readonly SolidColorBrush MutedBrush = new(Color.FromRgb(0x9A, 0xA4, 0xB2));

    private static readonly HashSet<string> AutoSaveProperties = new(StringComparer.Ordinal)
    {
        nameof(SelectedMode), nameof(OutputMode), nameof(HShifterMode), nameof(YieldResume),
        nameof(PrndNeutral), nameof(ManualTimeoutSeconds), nameof(PaddleHoldToAutoSeconds),
        nameof(ManualAntiStallEnabled), nameof(SyncWithGameDriveMode), nameof(AdaptiveModeEnabled),
        nameof(AdaptiveRelaxSeconds), nameof(BothPaddlesCycleMode), nameof(SuspendInPit),
        nameof(DriftMode), nameof(GatesBoundInGame), nameof(PulseMs),
        nameof(UpshiftCurveCsv), nameof(DownshiftCurveCsv)
    };

    private readonly IModuleUiContext _ctx;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _autoSaveTimer;
    private bool _isLoading;

    public TcuViewModel(IModuleUiContext ctx)
    {
        _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
        Modes = Enum.GetValues<TcuMode>();
        OutputModes = Enum.GetValues<TcuOutputMode>();
        HShifterModes = Enum.GetValues<HShifterMode>();
        YieldResumeModes = Enum.GetValues<YieldResumeMode>();
        PrndNeutralBehaviors = Enum.GetValues<PrndNeutralBehavior>();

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

    public TcuMode[] Modes { get; }
    public TcuOutputMode[] OutputModes { get; }
    public HShifterMode[] HShifterModes { get; }
    public YieldResumeMode[] YieldResumeModes { get; }
    public PrndNeutralBehavior[] PrndNeutralBehaviors { get; }

    // Settings properties
    [ObservableProperty] private TcuMode _selectedMode = TcuMode.Comfort;
    [ObservableProperty] private TcuOutputMode _outputMode = TcuOutputMode.Sequential;
    [ObservableProperty] private HShifterMode _hShifterMode = HShifterMode.Off;
    [ObservableProperty] private YieldResumeMode _yieldResume = YieldResumeMode.AutoNeutral;
    [ObservableProperty] private PrndNeutralBehavior _prndNeutral = PrndNeutralBehavior.HoldLast;
    [ObservableProperty] private double _manualTimeoutSeconds = 8.0;
    [ObservableProperty] private double _paddleHoldToAutoSeconds = 1.5;
    [ObservableProperty] private bool _manualAntiStallEnabled = true;
    [ObservableProperty] private bool _syncWithGameDriveMode = true;
    [ObservableProperty] private bool _adaptiveModeEnabled;
    [ObservableProperty] private double _adaptiveRelaxSeconds = 15.0;
    [ObservableProperty] private bool _bothPaddlesCycleMode = true;
    [ObservableProperty] private bool _suspendInPit = true;
    [ObservableProperty] private bool _driftMode;
    [ObservableProperty] private bool _gatesBoundInGame;
    [ObservableProperty] private int _pulseMs = 40;
    [ObservableProperty] private string _upshiftCurveCsv = "0.30, 0.36, 0.48, 0.65, 0.88";
    [ObservableProperty] private string _downshiftCurveCsv = "0.18, 0.22, 0.30, 0.40, 0.55";
    [ObservableProperty] private string _bindingConflictWarning = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    // Diagnostics properties
    [ObservableProperty] private string _stateText = "Suspended";
    [ObservableProperty] private string _overlaySubText = "READY";
    [ObservableProperty] private string _modeSelectorText = "Comfort / D";
    [ObservableProperty] private string _gearBadgeText = "--";
    [ObservableProperty] private Brush _gearBadgeBrush = ComfortBrush;
    [ObservableProperty] private string _rpmLoadText = "r=0.00 | L=0.00 | U=0.00 D=0.00";
    [ObservableProperty] private string _holdsText = "None";
    [ObservableProperty] private string _lastDecisionText = "None";
    [ObservableProperty] private string _learnedRatiosText = "(learning...)";
    [ObservableProperty] private int _shiftCount;

    partial void OnSelectedModeChanged(TcuMode value) => RefreshCurveStringsForMode(value);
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
    private void SaveGlobal() => Save(SettingsScope.Global, isAuto: false);

    [RelayCommand]
    private void SaveForCurrentCar() => Save(SettingsScope.CurrentCar, isAuto: false);

    private void LoadFromSettings()
    {
        _isLoading = true;
        try
        {
            var s = _ctx.GetSettings<TcuSettings>(TcuModule.ModuleId);
            SelectedMode = s.Mode;
            OutputMode = s.OutputMode;
            HShifterMode = s.HShifterMode;
            YieldResume = s.YieldResume;
            PrndNeutral = s.PrndNeutral;
            ManualTimeoutSeconds = s.ManualTimeoutSeconds;
            PaddleHoldToAutoSeconds = s.PaddleHoldToAutoSeconds;
            ManualAntiStallEnabled = s.ManualAntiStallEnabled;
            SyncWithGameDriveMode = s.SyncWithGameDriveMode;
            AdaptiveModeEnabled = s.AdaptiveModeEnabled;
            AdaptiveRelaxSeconds = s.AdaptiveRelaxSeconds;
            BothPaddlesCycleMode = s.BothPaddlesCycleMode;
            SuspendInPit = s.SuspendInPit;
            DriftMode = s.DriftMode;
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
            DownshiftRpmRatio = dArr
        };

        var updated = current with
        {
            Mode = SelectedMode,
            OutputMode = OutputMode,
            HShifterMode = HShifterMode,
            YieldResume = YieldResume,
            PrndNeutral = PrndNeutral,
            ManualTimeoutSeconds = Math.Clamp(ManualTimeoutSeconds, 1.0, 60.0),
            PaddleHoldToAutoSeconds = Math.Clamp(PaddleHoldToAutoSeconds, 0.0, 10.0),
            ManualAntiStallEnabled = ManualAntiStallEnabled,
            SyncWithGameDriveMode = SyncWithGameDriveMode,
            AdaptiveModeEnabled = AdaptiveModeEnabled,
            AdaptiveRelaxSeconds = Math.Clamp(AdaptiveRelaxSeconds, 3.0, 120.0),
            BothPaddlesCycleMode = BothPaddlesCycleMode,
            SuspendInPit = SuspendInPit,
            DriftMode = DriftMode,
            GatesBoundInGame = GatesBoundInGame,
            PulseMs = Math.Clamp(PulseMs, 20, 120),
            Comfort = SelectedMode == TcuMode.Comfort ? modeProfile : current.Comfort,
            Sport = SelectedMode == TcuMode.Sport ? modeProfile : current.Sport,
            Track = SelectedMode == TcuMode.Track ? modeProfile : current.Track
        };

        _ctx.SaveSettings(TcuModule.ModuleId, updated, scope);
        StatusMessage = isAuto ? "Applied automatically (Global)." : $"Saved TCU settings ({scope}).";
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
        if (!_ctx.Diagnostics.TryGet<TcuDiagnostics>(TcuModule.ModuleId, out var diag) || diag is null)
        {
            return;
        }

        StateText = diag.State.ToString();
        ModeSelectorText = $"{diag.Mode} / {diag.Selector}";
        GearBadgeText = FormatGearBadge(diag);
        GearBadgeBrush = BrushForDiagnostics(diag);
        OverlaySubText = FormatOverlaySubText(diag);
        RpmLoadText = $"r={diag.RpmRatio:F2} (eff {diag.EffectiveRpmRatio:F2}) | L={diag.Load:F2} | U={diag.UpThreshold:F2} D={diag.DownThreshold:F2}";
        HoldsText = diag.ActiveHolds.ToString();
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
            return diag.State == TcuState.ManualLocked ? "MANUAL LOCK" : "MANUAL";
        }

        return diag.Mode switch
        {
            TcuMode.Sport => "SPORT",
            TcuMode.Track => "TRACK",
            _ => "COMFORT"
        };
    }

    public static Brush BrushForDiagnostics(TcuDiagnostics diag)
    {
        if (diag.State is TcuState.Suspended or TcuState.YieldH)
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
}
