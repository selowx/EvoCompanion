using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Modules.Ffb.Logic;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.Modules.Ffb.UI;

public sealed partial class FfbViewModel : ObservableObject, IDisposable
{
    private static readonly SolidColorBrush GreenBrush = new(Color.FromRgb(0x3B, 0xD6, 0x71));
    private static readonly SolidColorBrush AmberBrush = new(Color.FromRgb(0xF5, 0xA6, 0x23));
    private static readonly SolidColorBrush RedBrush = new(Color.FromRgb(0xE1, 0x06, 0x00));
    private static readonly SolidColorBrush NeutralClipBrush = new(Color.FromRgb(0xA3, 0xAC, 0xB9));
    private static readonly SolidColorBrush AlertClipBrush = new(Color.FromRgb(0xFF, 0x4D, 0x4D));

    private static readonly HashSet<string> AutoSaveProperties = new(StringComparer.Ordinal)
    {
        nameof(FfbScale), nameof(SignalIsPostGain), nameof(ClipThresholdPercent), nameof(VertGBaseline),
        nameof(ActiveLoadGateEnabled), nameof(AutoSyncCarFfbGain),
        nameof(CurrentGainPct), nameof(NudgerEnabled), nameof(StraightLineNudgeEnabled),
        nameof(StepPctPerPress), nameof(GainMinPct), nameof(GainMaxPct), nameof(Notes)
    };

    private readonly IModuleUiContext _ctx;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _autoSaveTimer;
    private bool _isLoading;
    private string? _loadedCarId;

    public FfbViewModel(IModuleUiContext ctx)
    {
        _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));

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

    public event Action<FfbDiagnostics>? DiagnosticsUpdated;

    // Settings
    [ObservableProperty] private float _ffbScale = 1.0f;
    [ObservableProperty] private bool _signalIsPostGain = true;
    [ObservableProperty] private float _clipThresholdPercent = 95.0f;
    [ObservableProperty] private float _vertGBaseline;
    [ObservableProperty] private bool _activeLoadGateEnabled = true;
    [ObservableProperty] private bool _autoSyncCarFfbGain = true;
    [ObservableProperty] private float _currentGainPct = 100.0f;
    [ObservableProperty] private bool _nudgerEnabled;
    [ObservableProperty] private bool _straightLineNudgeEnabled;
    [ObservableProperty] private float _stepPctPerPress = 1.0f;
    [ObservableProperty] private float _gainMinPct = 20.0f;
    [ObservableProperty] private float _gainMaxPct = 150.0f;
    [ObservableProperty] private string _notes = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _hasActiveCar;
    [ObservableProperty] private string _saveForCarTooltip = "Drive a car in AC EVO to save a per-car override.";

    // Diagnostics
    [ObservableProperty] private double _instantPercent;
    [ObservableProperty] private double _peakHoldPercent;
    [ObservableProperty] private double _peakNeedleX;
    [ObservableProperty] private Brush _instantBarBrush = GreenBrush;
    [ObservableProperty] private string _widgetLeftText = "FFB 0% · PK 0%";
    [ObservableProperty] private string _widgetClipText = "CLIP 0.0%";
    [ObservableProperty] private Brush _widgetClipBrush = NeutralClipBrush;
    [ObservableProperty] private string _meterSummaryText = "0%  |  Peak 0%  |  Clip 5s: 0.0%";
    [ObservableProperty] private string _clipStatsText = "5s: 0.00% | Session: 0.00% | Filtered: 0.00%";
    [ObservableProperty] private string _percentilesText = "P50: 0.00 | P95: 0.00 | P99: 0.00";
    [ObservableProperty] private string _acceptedText = "Accepted: 0.0 s (0 samples)";
    [ObservableProperty] private string _rejectedText = "Gated: 0 | Impact: 0 (0 events) | Spike: 0";
    [ObservableProperty] private string _recommendationText = "Auto-gain advisor: collecting data...";
    [ObservableProperty] private string _nudgerStateText = "Disabled";

    // Calibration wizard (non-modal, disabled while Live outside pit)
    [ObservableProperty] private bool _isWizardAllowed = true;
    [ObservableProperty] private string _wizardAvailabilityMessage = string.Empty;
    [ObservableProperty] private float _wizardStartGainPct = 100.0f;
    [ObservableProperty] private int _wizardPressCount = 5;
    [ObservableProperty] private float _wizardObservedNewGainPct = 105.0f;
    [ObservableProperty] private string _wizardComputedStepText = "1.00 % / press";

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
        var defaults = new FfbSettings();
        _ctx.SaveSettings(FfbModule.ModuleId, defaults, SettingsScope.Global);
        if (_ctx.CurrentSession is not null)
        {
            _ctx.SaveSettings(FfbModule.ModuleId, defaults, SettingsScope.CurrentCar);
        }

        ApplyToProperties(defaults);
        StatusMessage = "Defaults restored.";
    }

    [RelayCommand]
    private void ComputeWizardStep()
    {
        if (WizardPressCount <= 0)
        {
            WizardComputedStepText = "Press count must be >= 1";
            return;
        }

        var step = MathF.Abs(WizardObservedNewGainPct - WizardStartGainPct) / WizardPressCount;
        if (step < 0.1f)
        {
            WizardComputedStepText = "No gain change detected";
            return;
        }

        StepPctPerPress = Math.Clamp(step, 0.1f, 20.0f);
        WizardComputedStepText = string.Create(CultureInfo.InvariantCulture, $"{StepPctPerPress:F2} % / press");
    }

    [RelayCommand]
    private void ApplyWizardCalibration()
    {
        if (!IsWizardAllowed)
        {
            StatusMessage = "Calibration wizard is locked while driving on track. Pause or enter pits first.";
            return;
        }

        ComputeWizardStep();
        CurrentGainPct = Math.Clamp(WizardObservedNewGainPct, GainMinPct, GainMaxPct);
        Save(SettingsScope.Global, isAuto: false);
        Save(SettingsScope.CurrentCar, isAuto: false);
        StatusMessage = string.Create(
            CultureInfo.InvariantCulture,
            $"Wizard applied: CurrentGain={CurrentGainPct:F1}%, Step={StepPctPerPress:F2}%/press, PostGain={SignalIsPostGain}.");
    }

    public static Brush BrushForLevel(float level)
    {
        if (level >= 0.95f)
        {
            return RedBrush;
        }

        return level >= 0.80f ? AmberBrush : GreenBrush;
    }

    public void Dispose()
    {
        _timer.Stop();
        _autoSaveTimer.Stop();
    }

    private void LoadFromSettings()
    {
        ApplyToProperties(_ctx.GetSettings<FfbSettings>(FfbModule.ModuleId));
    }

    private void ApplyToProperties(FfbSettings s)
    {
        _isLoading = true;
        try
        {
            FfbScale = s.FfbScale;
            SignalIsPostGain = s.SignalIsPostGain;
            ClipThresholdPercent = MathF.Round(s.ClipThreshold * 100.0f, 1);
            VertGBaseline = s.VertGBaseline;
            ActiveLoadGateEnabled = s.ActiveLoadGateEnabled;
            AutoSyncCarFfbGain = s.AutoSyncCarFfbGain;
            CurrentGainPct = s.CurrentGainPct;
            NudgerEnabled = s.NudgerEnabled;
            StraightLineNudgeEnabled = s.StraightLineNudgeEnabled;
            StepPctPerPress = s.StepPctPerPress;
            GainMinPct = s.GainMinPct;
            GainMaxPct = s.GainMaxPct;
            Notes = s.Notes;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void Save(SettingsScope scope, bool isAuto)
    {
        var current = _ctx.GetSettings<FfbSettings>(FfbModule.ModuleId);
        var updated = (current with
        {
            FfbScale = FfbScale,
            SignalIsPostGain = SignalIsPostGain,
            ClipThreshold = Math.Clamp(ClipThresholdPercent / 100.0f, 0.50f, 1.00f),
            VertGBaseline = VertGBaseline,
            ActiveLoadGateEnabled = ActiveLoadGateEnabled,
            AutoSyncCarFfbGain = AutoSyncCarFfbGain,
            CurrentGainPct = CurrentGainPct,
            NudgerEnabled = NudgerEnabled,
            StraightLineNudgeEnabled = StraightLineNudgeEnabled,
            StepPctPerPress = StepPctPerPress,
            GainMinPct = GainMinPct,
            GainMaxPct = GainMaxPct,
            Notes = Notes ?? string.Empty
        }).Clamp();

        _ctx.SaveSettings(FfbModule.ModuleId, updated, scope);
        if (!isAuto)
        {
            ApplyToProperties(updated);
        }

        StatusMessage = isAuto
            ? "Saved."
            : scope == SettingsScope.Global
                ? "Saved."
                : "Saved for car.";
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
            ? $"Save custom FFB settings for {carLabel}."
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

        if (!_ctx.Diagnostics.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var diag) || diag is null)
        {
            return;
        }

        InstantPercent = Math.Clamp(diag.Instant * 100.0, 0.0, 100.0);
        PeakHoldPercent = Math.Clamp(diag.PeakHold * 100.0, 0.0, 100.0);
        PeakNeedleX = Math.Clamp(PeakHoldPercent - 0.6, 0.0, 98.8);
        InstantBarBrush = BrushForLevel(diag.Instant);

        WidgetLeftText = string.Create(
            CultureInfo.InvariantCulture,
            $"FFB {diag.Instant * 100.0f:F0}% · PK {diag.PeakHold * 100.0f:F0}%");
        WidgetClipText = string.Create(
            CultureInfo.InvariantCulture,
            $"CLIP {diag.ClipFrac5s * 100.0f:F1}%");
        WidgetClipBrush = diag.ClipFrac5s >= 0.01f ? AlertClipBrush : NeutralClipBrush;

        MeterSummaryText = string.Create(
            CultureInfo.InvariantCulture,
            $"{diag.Instant * 100.0f:F0}% | Peak {diag.PeakHold * 100.0f:F0}% | Clip {diag.ClipFrac5s * 100.0f:F1}%");
        ClipStatsText = string.Create(
            CultureInfo.InvariantCulture,
            $"5s: {diag.ClipFrac5s * 100.0f:F2}% | Session: {diag.ClipFracSession * 100.0f:F2}% | Filtered: {diag.FilteredClipFrac * 100.0f:F2}%");
        PercentilesText = string.Create(
            CultureInfo.InvariantCulture,
            $"P50: {diag.P50:F2} | P95: {diag.P95:F2} | P99: {diag.P99:F2}");
        AcceptedText = string.Create(
            CultureInfo.InvariantCulture,
            $"Accepted: {diag.AcceptedSeconds:F1} s ({diag.AcceptedSamples} samples)");
        RejectedText = string.Create(
            CultureInfo.InvariantCulture,
            $"Gated: {diag.RejectedGated} (NotLive={diag.GatedNotLive}, Stale={diag.GatedStale}, Pit={diag.GatedInPit}, Slow={diag.GatedLowSpeed}, Straight={diag.GatedLowLoad}) | Impact: {diag.RejectedImpact} ({diag.ImpactCount} events) | Spike: {diag.RejectedSpike}");
        NudgerStateText = diag.NudgerState;
        IsWizardAllowed = diag.CanRunCalibrationWizard;
        WizardAvailabilityMessage = diag.CanRunCalibrationWizard
            ? string.Empty
            : "Wizard locked while Live on track. Pause the game or return to the pit lane to calibrate.";

        RecommendationText = diag.Recommendation is { } rec
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Current: {rec.CurrentGainPct:F1}% -> Recommended: {rec.RecommendedGainPct:F1}% (x{rec.Multiplier:F2}, conf {rec.Confidence * 100f:F0}%)")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"Current gain: {diag.CurrentGainPct:F1}% (collecting clean driving data...)");

        DiagnosticsUpdated?.Invoke(diag);
    }
}
