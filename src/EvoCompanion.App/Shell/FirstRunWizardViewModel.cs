using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using EvoCompanion.Input.Windows.DirectInput;
using EvoCompanion.Modules.Blinker;
using EvoCompanion.Modules.Blinker.Logic;
using EvoCompanion.Modules.Ffb;
using EvoCompanion.Modules.Ffb.Logic;
using EvoCompanion.Modules.Tcu;
using EvoCompanion.Modules.Tcu.Logic;
using EvoCompanion.Telemetry.Mock.Scenarios;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.App.Shell;

public sealed partial class FirstRunWizardViewModel : ObservableObject
{
    private static readonly SolidColorBrush ReadyTextBrush = new(Color.FromRgb(0x3B, 0xD6, 0x71));
    private static readonly SolidColorBrush ReadyBgBrush = new(Color.FromRgb(0x16, 0x2B, 0x20));
    private static readonly SolidColorBrush WarnTextBrush = new(Color.FromRgb(0xF5, 0xA6, 0x23));
    private static readonly SolidColorBrush WarnBgBrush = new(Color.FromRgb(0x2B, 0x21, 0x12));

    private readonly Bootstrapper _app;
    private readonly Action<string> _notify;
    private readonly Action<string> _openBindings;

    public FirstRunWizardViewModel(Bootstrapper app, Action<string> notify, Action<string> openBindings)
    {
        _app = app ?? throw new ArgumentNullException(nameof(app));
        _notify = notify ?? throw new ArgumentNullException(nameof(notify));
        _openBindings = openBindings ?? throw new ArgumentNullException(nameof(openBindings));

        TelemetrySources =
        [
            new(TelemetrySourceKind.AcEvo, "Live (AC EVO)"),
            new(TelemetrySourceKind.Mock, "Offline Demo")
        ];
        MockScenarios = ScenarioCatalog.Names;

        _selectedTelemetrySource = _app.AppSettings.TelemetrySource == TelemetrySourceKind.Mock
            ? TelemetrySourceKind.Mock
            : TelemetrySourceKind.AcEvo;
        _selectedMockScenario = _app.AppSettings.MockScenario;

        RefreshHardwareDetection();
        RefreshReadiness();
    }

    public SelectOption<TelemetrySourceKind>[] TelemetrySources { get; }
    public IReadOnlyList<string> MockScenarios { get; }
    public ObservableCollection<string> DetectedDevices { get; } = [];

    [ObservableProperty] private TelemetrySourceKind _selectedTelemetrySource;
    [ObservableProperty] private string _selectedMockScenario;
    [ObservableProperty] private string _vJoySummary = "Checking...";
    [ObservableProperty] private string _wizardStatus = string.Empty;

    // Live per-module essential-binding readiness
    [ObservableProperty] private string _tcuStatusBadge = "READY";
    [ObservableProperty] private Brush _tcuStatusBrush = ReadyTextBrush;
    [ObservableProperty] private Brush _tcuStatusBg = ReadyBgBrush;
    [ObservableProperty] private string _tcuWarningText = string.Empty;

    [ObservableProperty] private string _blinkerStatusBadge = "READY";
    [ObservableProperty] private Brush _blinkerStatusBrush = ReadyTextBrush;
    [ObservableProperty] private Brush _blinkerStatusBg = ReadyBgBrush;
    [ObservableProperty] private string _blinkerWarningText = string.Empty;

    [ObservableProperty] private string _ffbStatusBadge = "READY";
    [ObservableProperty] private Brush _ffbStatusBrush = ReadyTextBrush;
    [ObservableProperty] private Brush _ffbStatusBg = ReadyBgBrush;
    [ObservableProperty] private string _ffbWarningText = string.Empty;

    public bool IsMockSelected => SelectedTelemetrySource == TelemetrySourceKind.Mock;
    public bool HasTcuWarning => !string.IsNullOrEmpty(TcuWarningText);
    public bool HasBlinkerWarning => !string.IsNullOrEmpty(BlinkerWarningText);
    public bool HasFfbWarning => !string.IsNullOrEmpty(FfbWarningText);

    partial void OnSelectedTelemetrySourceChanged(TelemetrySourceKind value) => OnPropertyChanged(nameof(IsMockSelected));
    partial void OnTcuWarningTextChanged(string value) => OnPropertyChanged(nameof(HasTcuWarning));
    partial void OnBlinkerWarningTextChanged(string value) => OnPropertyChanged(nameof(HasBlinkerWarning));
    partial void OnFfbWarningTextChanged(string value) => OnPropertyChanged(nameof(HasFfbWarning));

    public void RefreshReadiness()
    {
        var actions = _app.Bindings.Actions;
        var inputs = _app.Bindings.Inputs;

        // 1. TCU Autoshifter — strictly essential outputs only
        var tcuSettings = _app.LayeredSettings.Get<TcuSettings>(TcuModule.ModuleId);
        var tcuMissing = new List<string>(3);
        if (tcuSettings.OutputMode == TcuOutputMode.DirectSlot)
        {
            if (!actions.ContainsKey("tcu.slot_1"))
            {
                tcuMissing.Add("Gear Slot 1 output");
            }

            if (!actions.ContainsKey("tcu.slot_2"))
            {
                tcuMissing.Add("Gear Slot 2 output");
            }

            if (!_app.DispatcherService.IsVJoyAvailable)
            {
                tcuMissing.Add("vJoy driver (needed for Direct-Slot)");
            }
        }
        else
        {
            if (!actions.ContainsKey(ShiftExecutor.ActionShiftUp))
            {
                tcuMissing.Add("Shift Up output");
            }

            if (!actions.ContainsKey(ShiftExecutor.ActionShiftDown))
            {
                tcuMissing.Add("Shift Down output");
            }
        }

        ApplyStatus(
            tcuMissing,
            v => TcuStatusBadge = v,
            v => TcuStatusBrush = v,
            v => TcuStatusBg = v,
            v => TcuWarningText = v);

        // 2. Turn Blinker — cancel outputs (+ L/R inputs only if user forced Shadow fallback)
        var blinkerSettings = _app.LayeredSettings.Get<BlinkerSettings>(BlinkerModule.ModuleId);
        var blinkerMissing = new List<string>(4);
        if (!actions.ContainsKey(BlinkerModule.CancelLeftActionId))
        {
            blinkerMissing.Add("Cancel Left output");
        }

        if (!actions.ContainsKey(BlinkerModule.CancelRightActionId))
        {
            blinkerMissing.Add("Cancel Right output");
        }

        if (blinkerSettings.TrackingSource == TrackingSourceMode.Shadow)
        {
            if (!HasInput(inputs, IndicatorTracker.LeftInputId))
            {
                blinkerMissing.Add("Left Indicator input (Button Tracking mode)");
            }

            if (!HasInput(inputs, IndicatorTracker.RightInputId))
            {
                blinkerMissing.Add("Right Indicator input (Button Tracking mode)");
            }
        }

        ApplyStatus(
            blinkerMissing,
            v => BlinkerStatusBadge = v,
            v => BlinkerStatusBrush = v,
            v => BlinkerStatusBg = v,
            v => BlinkerWarningText = v);

        // 3. FFB Helpers — zero bindings required unless semi-auto hotkey nudger is enabled
        var ffbSettings = _app.LayeredSettings.Get<FfbSettings>(FfbModule.ModuleId);
        var ffbMissing = new List<string>(2);
        if (ffbSettings.NudgerEnabled)
        {
            if (!actions.ContainsKey(FfbModule.GainUpActionId))
            {
                ffbMissing.Add("In-Game FFB Gain + output");
            }

            if (!actions.ContainsKey(FfbModule.GainDownActionId))
            {
                ffbMissing.Add("In-Game FFB Gain - output");
            }
        }

        ApplyStatus(
            ffbMissing,
            v => FfbStatusBadge = v,
            v => FfbStatusBrush = v,
            v => FfbStatusBg = v,
            v => FfbWarningText = v);
    }

    [RelayCommand]
    private void OpenBindings(string filter)
    {
        _openBindings(string.IsNullOrWhiteSpace(filter) ? "Essentials" : filter);
    }

    [RelayCommand]
    private void RefreshHardwareDetection()
    {
        VJoySummary = _app.DispatcherService.IsVJoyAvailable
            ? "vJoy: Ready"
            : "vJoy: Not installed (optional)";

        DetectedDevices.Clear();
        try
        {
            var devices = DeviceCatalog.EnumerateDevices();
            if (devices.Count == 0)
            {
                DetectedDevices.Add("No DirectInput devices detected.");
            }
            else
            {
                foreach (var dev in devices)
                {
                    DetectedDevices.Add($"{dev.ProductName}  ({dev.ButtonCount} btn · {dev.AxisCount} axes · {dev.PovCount} POV)");
                }
            }
        }
        catch (Exception ex)
        {
            DetectedDevices.Add($"Scan error: {ex.Message}");
        }

        RefreshReadiness();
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
        WizardStatus = SelectedTelemetrySource == TelemetrySourceKind.Mock
            ? $"Switched to Offline Demo ({SelectedMockScenario})."
            : "Switched to Live (AC EVO) telemetry.";
        _notify(WizardStatus);
    }

    private static bool HasInput(IReadOnlyDictionary<string, List<InputBinding>> inputs, string id)
        => inputs.TryGetValue(id, out var list) && list.Count > 0;

    private static void ApplyStatus(
        List<string> missing,
        Action<string> setBadge,
        Action<Brush> setBrush,
        Action<Brush> setBg,
        Action<string> setWarning)
    {
        if (missing.Count == 0)
        {
            setBadge("READY");
            setBrush(ReadyTextBrush);
            setBg(ReadyBgBrush);
            setWarning(string.Empty);
        }
        else
        {
            setBadge("NEEDS BINDINGS");
            setBrush(WarnTextBrush);
            setBg(WarnBgBrush);
            setWarning("Missing: " + string.Join(", ", missing));
        }
    }
}
