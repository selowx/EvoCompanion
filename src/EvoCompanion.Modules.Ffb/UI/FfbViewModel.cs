using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Modules.Ffb.Logic;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.Modules.Ffb.UI;

public sealed partial class FfbViewModel : ObservableObject
{
    private static readonly SolidColorBrush GreenBrush = new(Color.FromRgb(0x50, 0xFA, 0x7B));
    private static readonly SolidColorBrush AmberBrush = new(Color.FromRgb(0xFF, 0xB8, 0x6C));
    private static readonly SolidColorBrush RedBrush = new(Color.FromRgb(0xFF, 0x55, 0x55));

    private readonly IModuleUiContext _ctx;
    private readonly DispatcherTimer _timer;

    public FfbViewModel(IModuleUiContext ctx)
    {
        _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
        LoadFromSettings();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += OnRefreshTick;
        _timer.Start();
    }

    public event Action<FfbDiagnostics>? DiagnosticsUpdated;

    // Settings
    [ObservableProperty] private float _ffbScale = 1.0f;
    [ObservableProperty] private bool _signalIsPostGain = true;
    [ObservableProperty] private float _clipThreshold = 0.95f;
    [ObservableProperty] private float _vertGBaseline;
    [ObservableProperty] private float _currentGainPct = 100.0f;
    [ObservableProperty] private bool _nudgerEnabled;
    [ObservableProperty] private bool _straightLineNudgeEnabled;
    [ObservableProperty] private float _stepPctPerPress = 1.0f;
    [ObservableProperty] private float _gainMinPct = 20.0f;
    [ObservableProperty] private float _gainMaxPct = 150.0f;
    [ObservableProperty] private string _notes = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    // Diagnostics
    [ObservableProperty] private double _instantPercent;
    [ObservableProperty] private double _peakHoldPercent;
    [ObservableProperty] private Brush _instantBarBrush = GreenBrush;
    [ObservableProperty] private string _meterSummaryText = "0%  |  Peak 0%  |  Clip 5s: 0.0%";
    [ObservableProperty] private string _clipStatsText = "5s: 0.00% | Session: 0.00% | Filtered: 0.00%";
    [ObservableProperty] private string _percentilesText = "P50: 0.00 | P95: 0.00 | P99: 0.00";
    [ObservableProperty] private string _acceptedText = "Accepted: 0.0 s (0 samples)";
    [ObservableProperty] private string _rejectedText = "Gated: 0 | Impact: 0 (0 events) | Spike: 0";
    [ObservableProperty] private string _recommendationText = "Auto-gain advisor: collecting data...";
    [ObservableProperty] private string _nudgerStateText = "Disabled";

    [RelayCommand]
    private void SaveGlobal() => Save(SettingsScope.Global);

    [RelayCommand]
    private void SaveForCurrentCar() => Save(SettingsScope.CurrentCar);

    [RelayCommand]
    private void ResetDefaults()
    {
        ApplyToProperties(new FfbSettings());
        StatusMessage = "Defaults loaded (click Save to apply).";
    }

    public static Brush BrushForLevel(float level)
    {
        if (level >= 0.95f)
        {
            return RedBrush;
        }

        return level >= 0.80f ? AmberBrush : GreenBrush;
    }

    private void LoadFromSettings()
    {
        ApplyToProperties(_ctx.GetSettings<FfbSettings>(FfbModule.ModuleId));
    }

    private void ApplyToProperties(FfbSettings s)
    {
        FfbScale = s.FfbScale;
        SignalIsPostGain = s.SignalIsPostGain;
        ClipThreshold = s.ClipThreshold;
        VertGBaseline = s.VertGBaseline;
        CurrentGainPct = s.CurrentGainPct;
        NudgerEnabled = s.NudgerEnabled;
        StraightLineNudgeEnabled = s.StraightLineNudgeEnabled;
        StepPctPerPress = s.StepPctPerPress;
        GainMinPct = s.GainMinPct;
        GainMaxPct = s.GainMaxPct;
        Notes = s.Notes;
    }

    private void Save(SettingsScope scope)
    {
        var current = _ctx.GetSettings<FfbSettings>(FfbModule.ModuleId);
        var updated = (current with
        {
            FfbScale = FfbScale,
            SignalIsPostGain = SignalIsPostGain,
            ClipThreshold = ClipThreshold,
            VertGBaseline = VertGBaseline,
            CurrentGainPct = CurrentGainPct,
            NudgerEnabled = NudgerEnabled,
            StraightLineNudgeEnabled = StraightLineNudgeEnabled,
            StepPctPerPress = StepPctPerPress,
            GainMinPct = GainMinPct,
            GainMaxPct = GainMaxPct,
            Notes = Notes ?? string.Empty
        }).Clamp();

        _ctx.SaveSettings(FfbModule.ModuleId, updated, scope);
        ApplyToProperties(updated);
        StatusMessage = scope == SettingsScope.Global
            ? "Saved global FFB settings."
            : "Saved per-car FFB settings.";
    }

    private void OnRefreshTick(object? sender, EventArgs e)
    {
        if (!_ctx.Diagnostics.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var diag) || diag is null)
        {
            return;
        }

        InstantPercent = Math.Clamp(diag.Instant * 100.0, 0.0, 100.0);
        PeakHoldPercent = Math.Clamp(diag.PeakHold * 100.0, 0.0, 100.0);
        InstantBarBrush = BrushForLevel(diag.Instant);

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
            $"Gated: {diag.RejectedGated} (NotLive={diag.GatedNotLive}, Stale={diag.GatedStale}, Pit={diag.GatedInPit}, Slow={diag.GatedLowSpeed}) | Impact: {diag.RejectedImpact} ({diag.ImpactCount} events) | Spike: {diag.RejectedSpike}");
        NudgerStateText = diag.NudgerState;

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
