using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Core.Config;
using EvoCompanion.Input.Windows.DirectInput;

namespace EvoCompanion.App.Shell;

public sealed partial class FirstRunWizardViewModel : ObservableObject
{
    private readonly Bootstrapper _app;
    private readonly Action<string> _notify;

    public FirstRunWizardViewModel(Bootstrapper app, Action<string> notify)
    {
        _app = app ?? throw new ArgumentNullException(nameof(app));
        _notify = notify ?? throw new ArgumentNullException(nameof(notify));

        TelemetrySources = Enum.GetValues<TelemetrySourceKind>();
        _selectedTelemetrySource = _app.AppSettings.TelemetrySource;
        RefreshHardwareDetection();
    }

    public TelemetrySourceKind[] TelemetrySources { get; }
    public ObservableCollection<string> DetectedDevices { get; } = [];

    [ObservableProperty] private TelemetrySourceKind _selectedTelemetrySource;
    [ObservableProperty] private string _vJoySummary = "Checking...";
    [ObservableProperty] private string _wizardStatus = string.Empty;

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
    }

    [RelayCommand]
    private void ApplyTelemetrySource()
    {
        var updated = _app.AppSettings with { TelemetrySource = SelectedTelemetrySource };
        _app.UpdateAppSettings(updated, restartTelemetry: true);
        WizardStatus = $"Telemetry source set to {SelectedTelemetrySource}.";
        _notify(WizardStatus);
    }
}
