using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Blinker.Logic;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.Modules.Blinker.UI;

public sealed partial class BlinkerViewModel : ObservableObject, IDisposable
{
    private static readonly SolidColorBrush ActiveGreenBrush = new(Color.FromRgb(0x3B, 0xD6, 0x71));
    private static readonly SolidColorBrush HazardAmberBrush = new(Color.FromRgb(0xF5, 0xA6, 0x23));
    private static readonly SolidColorBrush InactiveBrush = new(Color.FromRgb(0x26, 0x2C, 0x38));
    private static readonly SolidColorBrush ArmedBorderBrush = new(Color.FromRgb(0xF5, 0xA6, 0x23));
    private static readonly SolidColorBrush DefaultBorderBrush = new(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

    private static readonly HashSet<string> AutoSaveProperties = new(StringComparer.Ordinal)
    {
        nameof(ArmDeg), nameof(ReturnDeg), nameof(ArmDwell), nameof(ScaleWithLock),
        nameof(SteerSource), nameof(WheelRotationDeg), nameof(SteerLockDegText),
        nameof(TrackingSource), nameof(ComfortEnabled), nameof(ComfortDuration),
        nameof(ComfortMinSpeed), nameof(Cooldown), nameof(ConfirmTimeout), nameof(HazardBlocksLR)
    };

    private readonly IModuleUiContext _ctx;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _autoSaveTimer;
    private bool _isLoading;
    private string? _loadedCarId;

    public BlinkerViewModel(IModuleUiContext ctx)
    {
        _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
        SteerSourceModes =
        [
            new(SteerSourceMode.Auto, "Auto (Recommended)"),
            new(SteerSourceMode.Telemetry, "Game Steering Telemetry"),
            new(SteerSourceMode.Hardware, "Wheel Hardware Axis")
        ];
        TrackingSourceModes =
        [
            new(TrackingSourceMode.Auto, "Auto (Recommended)"),
            new(TrackingSourceMode.Telemetry, "Game Telemetry Only"),
            new(TrackingSourceMode.Shadow, "Button Tracking Only")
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

    public SelectOption<SteerSourceMode>[] SteerSourceModes { get; }
    public SelectOption<TrackingSourceMode>[] TrackingSourceModes { get; }

    // Settings
    [ObservableProperty] private float _armDeg = 50.0f;
    [ObservableProperty] private float _returnDeg = 18.0f;
    [ObservableProperty] private double _armDwell = 0.10;
    [ObservableProperty] private bool _scaleWithLock = true;
    [ObservableProperty] private SteerSourceMode _steerSource = SteerSourceMode.Auto;
    [ObservableProperty] private float _wheelRotationDeg = 900.0f;
    [ObservableProperty] private string _steerLockDegText = string.Empty;
    [ObservableProperty] private TrackingSourceMode _trackingSource = TrackingSourceMode.Auto;
    [ObservableProperty] private bool _comfortEnabled;
    [ObservableProperty] private double _comfortDuration = 3.0;
    [ObservableProperty] private float _comfortMinSpeed = 50.0f;
    [ObservableProperty] private double _cooldown = 0.35;
    [ObservableProperty] private double _confirmTimeout = 0.60;
    [ObservableProperty] private bool _hazardBlocksLR = true;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _hasActiveCar;
    [ObservableProperty] private string _saveForCarTooltip = "Drive a car in AC EVO to save a per-car override.";

    // Diagnostics
    [ObservableProperty] private string _stateText = "Off";
    [ObservableProperty] private string _directionText = "None";
    [ObservableProperty] private string _trackingSourceText = "Shadow";
    [ObservableProperty] private string _steeringText = "θ=0.0° | s=0.0°";
    [ObservableProperty] private string _thresholdsText = "Arm=50.0° | Return=18.0°";
    [ObservableProperty] private string _emitStatsText = "Emits: 0 | Last: --";
    [ObservableProperty] private string _unavailableReason = string.Empty;
    [ObservableProperty] private Brush _leftArrowBrush = InactiveBrush;
    [ObservableProperty] private Brush _rightArrowBrush = InactiveBrush;
    [ObservableProperty] private Brush _widgetBorderBrush = DefaultBorderBrush;
    [ObservableProperty] private Brush _topAccentBrush = InactiveBrush;
    [ObservableProperty] private double _armProgressPercent;
    [ObservableProperty] private Brush _armProgressBrush = ActiveGreenBrush;
    [ObservableProperty] private string _widgetSubText = "OFF";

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
        var defaults = new BlinkerSettings();
        _ctx.SaveSettings(BlinkerModule.ModuleId, defaults, SettingsScope.Global);
        if (_ctx.CurrentSession is not null)
        {
            _ctx.SaveSettings(BlinkerModule.ModuleId, defaults, SettingsScope.CurrentCar);
        }

        ApplyToProperties(defaults);
        StatusMessage = "Defaults restored.";
    }

    public void Dispose()
    {
        _timer.Stop();
        _autoSaveTimer.Stop();
    }

    private void LoadFromSettings()
    {
        var s = _ctx.GetSettings<BlinkerSettings>(BlinkerModule.ModuleId);
        ApplyToProperties(s);
    }

    private void ApplyToProperties(BlinkerSettings s)
    {
        _isLoading = true;
        try
        {
            ArmDeg = s.ArmDeg;
            ReturnDeg = s.ReturnDeg;
            ArmDwell = s.ArmDwell;
            ScaleWithLock = s.ScaleWithLock;
            SteerSource = s.SteerSource;
            WheelRotationDeg = s.WheelRotationDeg;
            SteerLockDegText = s.SteerLockDeg.HasValue
                ? s.SteerLockDeg.Value.ToString("F0", CultureInfo.InvariantCulture)
                : string.Empty;
            TrackingSource = s.TrackingSource;
            ComfortEnabled = s.ComfortEnabled;
            ComfortDuration = s.ComfortDuration;
            ComfortMinSpeed = s.ComfortMinSpeed;
            Cooldown = s.Cooldown;
            ConfirmTimeout = s.ConfirmTimeout;
            HazardBlocksLR = s.HazardBlocksLR;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void Save(SettingsScope scope, bool isAuto)
    {
        float? steerLock = null;
        if (!string.IsNullOrWhiteSpace(SteerLockDegText))
        {
            if (float.TryParse(SteerLockDegText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            {
                steerLock = parsed;
            }
            else
            {
                StatusMessage = "Invalid Steer Lock (deg): leave blank for auto or enter a number.";
                return;
            }
        }

        var updated = new BlinkerSettings
        {
            ArmDeg = ArmDeg,
            ReturnDeg = ReturnDeg,
            ArmDwell = ArmDwell,
            ScaleWithLock = ScaleWithLock,
            SteerSource = SteerSource,
            WheelRotationDeg = WheelRotationDeg,
            SteerLockDeg = steerLock,
            TrackingSource = TrackingSource,
            ComfortEnabled = ComfortEnabled,
            ComfortDuration = ComfortDuration,
            ComfortMinSpeed = ComfortMinSpeed,
            Cooldown = Cooldown,
            ConfirmTimeout = ConfirmTimeout,
            HazardBlocksLR = HazardBlocksLR
        }.Clamp();

        _ctx.SaveSettings(BlinkerModule.ModuleId, updated, scope);
        ApplyToProperties(updated);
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
            ? $"Save custom Blinker settings for {carLabel}."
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

        if (!_ctx.Diagnostics.TryGet<BlinkerDiagnostics>(BlinkerModule.ModuleId, out var snap) || snap is null)
        {
            return;
        }

        StateText = snap.State.ToString();
        DirectionText = snap.Direction.ToString();
        TrackingSourceText = snap.TrackingSource.ToString();
        SteeringText = string.Create(
            CultureInfo.InvariantCulture,
            $"θ={snap.SteerAngleDeg:F1}° | s={snap.SignedProgressDeg:F1}°");
        ThresholdsText = string.Create(
            CultureInfo.InvariantCulture,
            $"Arm={snap.ArmThresholdDeg:F1}° | Return={snap.ReturnThresholdDeg:F1}°");
        var lastEmit = snap.LastEmitTime.HasValue
            ? string.Create(CultureInfo.InvariantCulture, $"{snap.LastEmitTime.Value:F2}s")
            : "--";
        EmitStatsText = string.Create(
            CultureInfo.InvariantCulture,
            $"Emits: {snap.EmitCount} | Last: {lastEmit}");
        UnavailableReason = snap.SteerAvailable ? string.Empty : snap.UnavailableReason;

        if (snap.State == BlinkerState.Hazard || snap.TrackedState == IndicatorState.Hazard)
        {
            LeftArrowBrush = HazardAmberBrush;
            RightArrowBrush = HazardAmberBrush;
            WidgetBorderBrush = HazardAmberBrush;
            TopAccentBrush = HazardAmberBrush;
            ArmProgressPercent = 100.0;
            ArmProgressBrush = HazardAmberBrush;
            WidgetSubText = "HAZARD";
        }
        else if (snap.TrackedState == IndicatorState.Left || snap.Direction == BlinkerDirection.Left)
        {
            LeftArrowBrush = ActiveGreenBrush;
            RightArrowBrush = InactiveBrush;
            var armed = snap.State == BlinkerState.Armed;
            WidgetBorderBrush = armed ? ArmedBorderBrush : DefaultBorderBrush;
            TopAccentBrush = armed ? HazardAmberBrush : ActiveGreenBrush;
            ArmProgressPercent = armed
                ? 100.0
                : snap.ArmThresholdDeg > 1f
                    ? Math.Clamp((snap.SignedProgressDeg / snap.ArmThresholdDeg) * 100.0, 0.0, 100.0)
                    : 0.0;
            ArmProgressBrush = armed ? HazardAmberBrush : ActiveGreenBrush;
            WidgetSubText = armed ? "ARMED" : "LEFT";
        }
        else if (snap.TrackedState == IndicatorState.Right || snap.Direction == BlinkerDirection.Right)
        {
            LeftArrowBrush = InactiveBrush;
            RightArrowBrush = ActiveGreenBrush;
            var armed = snap.State == BlinkerState.Armed;
            WidgetBorderBrush = armed ? ArmedBorderBrush : DefaultBorderBrush;
            TopAccentBrush = armed ? HazardAmberBrush : ActiveGreenBrush;
            ArmProgressPercent = armed
                ? 100.0
                : snap.ArmThresholdDeg > 1f
                    ? Math.Clamp((snap.SignedProgressDeg / snap.ArmThresholdDeg) * 100.0, 0.0, 100.0)
                    : 0.0;
            ArmProgressBrush = armed ? HazardAmberBrush : ActiveGreenBrush;
            WidgetSubText = armed ? "ARMED" : "RIGHT";
        }
        else
        {
            LeftArrowBrush = InactiveBrush;
            RightArrowBrush = InactiveBrush;
            WidgetBorderBrush = DefaultBorderBrush;
            TopAccentBrush = InactiveBrush;
            ArmProgressPercent = 0.0;
            ArmProgressBrush = ActiveGreenBrush;
            WidgetSubText = "OFF";
        }
    }
}
