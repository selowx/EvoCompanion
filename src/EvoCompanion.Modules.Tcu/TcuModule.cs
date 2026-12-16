using System.Text.Json.Nodes;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Modules.Tcu;

public sealed class TcuModule : IModule
{
    public const string ModuleId = "tcu";

    private readonly SignalConditioner _conditioner = new();
    private readonly GearRatioLearner _learner = new();
    private readonly SlipDetector _slipDetector = new();
    private readonly DrivingHolds _holds = new();
    private readonly KickdownDetector _kickdown = new();
    private readonly OverrideStateMachine _overrideSm = new();
    private readonly AdaptiveModeController _adaptive = new();
    private readonly CruiseDetector _cruise = new();
    private readonly ShiftPlanner _planner = new();
    private readonly ShiftExecutor _executor = new();

    private IModuleContext? _ctx;
    private TcuSettings _settings = new();
    private TcuMode _activeMode = TcuMode.Comfort;
    private TcuMode _effectiveMode = TcuMode.Comfort;
    private TcuSelector _selector = TcuSelector.D;
    private ShiftCurves _curves = new(TcuModeProfile.CreateComfort().UpshiftRpmRatio, TcuModeProfile.CreateComfort().DownshiftRpmRatio);
    private ShiftDecision _lastDecision = ShiftDecision.None();
    private double _lastReverseWarnTime = -10.0;
    private double _lastGameAutoShifterWarnTime = double.NegativeInfinity;
    private string? _lastGameModeName;
    private int? _lastGameModeIndex;
    private bool? _inferredReverseIndexOrder;
    private bool _hasLoadedSettings;
    private TcuMode _lastConfiguredMode = TcuMode.Comfort;
    private bool _lastSyncWithGameDriveMode = true;
    private bool _lastReverseGameDriveModeOrder;
    private string _currentCarId = string.Empty;
    private string _currentCarDisplayName = string.Empty;
    private int? _currentSessionMaxGear;
    private bool _isRaceCarDetected;
    private TcuState _lastLoggedState = TcuState.Suspended;
    private bool _lastLoggedDriftHold;
    private IReadOnlyDictionary<int, (float K, bool Valid)> _cachedLearnedRatios = new Dictionary<int, (float, bool)>();
    private double _lastRatiosSnapshotTime = double.NegativeInfinity;

    public ModuleDescriptor Descriptor { get; } = new(
        ModuleId,
        "Automatic Transmission (TCU)",
        new Version(1, 0),
        "Load-based realistic automatic transmission with hysteresis, ratio learning, and hardware override modes.");

    public void Register(IModuleRegistrar registrar)
    {
        registrar.DeclareInput(new LogicalInputDef("tcu.paddle_up", "Paddle Up", InputKind.Button));
        registrar.DeclareInput(new LogicalInputDef("tcu.paddle_down", "Paddle Down", InputKind.Button));
        registrar.DeclareInput(new LogicalInputDef("tcu.manual_toggle", "Manual Mode Toggle", InputKind.Button));
        registrar.DeclareInput(new LogicalInputDef("tcu.mode_cycle", "Driving Mode Cycle", InputKind.Button));
        registrar.DeclareInput(new LogicalInputDef("tcu.gate_R", "H-Shifter Gate R", InputKind.Button));
        for (var g = 1; g <= 7; g++)
        {
            registrar.DeclareInput(new LogicalInputDef($"tcu.gate_{g}", $"H-Shifter Gate {g}", InputKind.Button));
        }

        registrar.DeclareAction(new LogicalActionDef(ShiftExecutor.ActionShiftUp, "Shift Up", ActionKind.Pulse, 40));
        registrar.DeclareAction(new LogicalActionDef(ShiftExecutor.ActionShiftDown, "Shift Down", ActionKind.Pulse, 40));
        registrar.DeclareAction(new LogicalActionDef("tcu.slot_R", "Gear Slot R", ActionKind.Hold));
        for (var g = 1; g <= 8; g++)
        {
            registrar.DeclareAction(new LogicalActionDef($"tcu.slot_{g}", $"Gear Slot {g}", ActionKind.Hold));
        }

        registrar.DeclareSettings<TcuSettings>(ModuleId);
    }

    public void Start(IModuleContext context)
    {
        _ctx = context ?? throw new ArgumentNullException(nameof(context));
        ReloadSettings();
    }

    public void OnSessionChanged(SessionInfo session)
    {
        _conditioner.Reset();
        _learner.Reset();
        _slipDetector.Reset();
        _holds.Reset();
        _kickdown.Reset();
        _overrideSm.Reset();
        _adaptive.Reset();
        _cruise.Reset();
        _planner.ResetDwells();
        _executor.Reset();
        _lastGameModeName = null;
        _lastGameModeIndex = null;
        _inferredReverseIndexOrder = null;
        _hasLoadedSettings = false;
        _lastGameAutoShifterWarnTime = double.NegativeInfinity;
        _currentCarId = session.CarId ?? string.Empty;
        _currentCarDisplayName = session.CarDisplayName ?? string.Empty;
        _currentSessionMaxGear = session.MaxGear;
        _isRaceCarDetected = CarCategoryClassifier.IsRaceCar(_currentCarId, _currentCarDisplayName);
        _lastLoggedState = TcuState.Suspended;
        _lastLoggedDriftHold = false;
        _lastRatiosSnapshotTime = double.NegativeInfinity;

        ReloadSettings();
        _learner.SetSessionMaxGear(session.MaxGear);
        if (_learner.LoadPersisted(_settings.LearnedRatios, session.StaticMaxRpm))
        {
            PersistLearnedRatios();
        }

        _cachedLearnedRatios = _learner.Snapshot();
        if (_ctx is not null && _ctx.Logger.IsEnabled(LogLevel.Information))
        {
            var enabledForCar = CarCategoryClassifier.ShouldEnableTcu(
                _settings.CarPolicy,
                _currentCarId,
                _currentCarDisplayName,
                _currentSessionMaxGear);
            _ctx.Logger.LogInformation(
                "TCU session: '{Car}' (maxGear={MaxGear}, policy={Policy}, active={Active}, mode={Mode}).",
                string.IsNullOrWhiteSpace(_currentCarDisplayName) ? _currentCarId : _currentCarDisplayName,
                _currentSessionMaxGear,
                _settings.CarPolicy,
                enabledForCar,
                _activeMode);
        }
    }

    public void OnSettingsChanged()
    {
        ReloadSettings();
    }

    public void OnTick(in TickContext tick)
    {
        if (_ctx is null)
        {
            return;
        }

        var frame = tick.Frame;
        if (!CarCategoryClassifier.ShouldEnableTcu(_settings.CarPolicy, _currentCarId, _currentCarDisplayName, _currentSessionMaxGear))
        {
            _executor.Abort(_ctx.Actions);
            _planner.ResetDwells();
            _cruise.Reset();
            PublishDiagnostics(TcuState.DisabledForCar, frame, default, TcuHoldFlags.None, isCruising: false);
            return;
        }

        if (frame.Status == GameStatus.Live &&
            frame.IsFresh &&
            frame.GameAutoShifterOn &&
            (double.IsNegativeInfinity(_lastGameAutoShifterWarnTime) || tick.Time - _lastGameAutoShifterWarnTime >= 30.0))
        {
            _lastGameAutoShifterWarnTime = tick.Time;
            _ctx.Diagnostics.Notify(
                NotificationLevel.Warning,
                "AC EVO's built-in Auto-Shifter is enabled and may conflict with EvoCompanion TCU. Disable Auto-Shifter in AC EVO assists.");
        }

        var signals = frame.Status == GameStatus.Live && frame.IsFresh
            ? _conditioner.Update(in frame, tick.Time, tick.Dt)
            : default;

        _executor.ProcessFeedback(tick.Feedback);
        _executor.Update(
            frame.Gear,
            tick.Time,
            _settings,
            _ctx.Actions,
            _ctx.Diagnostics,
            learnedMax =>
            {
                _learner.LearnMaxGear(learnedMax);
                if (_ctx.Logger.IsEnabled(LogLevel.Information))
                {
                    _ctx.Logger.LogInformation("TCU learned max gear: {MaxGear}.", learnedMax);
                }
            },
            (fromGear, expectedGear) =>
            {
                if (_ctx.Logger.IsEnabled(LogLevel.Warning))
                {
                    _ctx.Logger.LogWarning(
                        "TCU shift timeout: G{FromGear} -> G{ExpectedGear} not confirmed within {Timeout:F2}s (suspending 2s).",
                        fromGear,
                        expectedGear,
                        _settings.ConfirmTimeout);
                }
            });

        var isAuto = _overrideSm.Update(
            tick.Time,
            in frame,
            in signals,
            tick.Inputs,
            tick.InputState,
            _settings,
            _executor.WasPendingOrRecent(tick.Time),
            ref _selector,
            ref _activeMode,
            out var modeChanged,
            out var enteredSuspended,
            out var enteredYieldH);

        if (modeChanged)
        {
            _adaptive.Reset();
            _effectiveMode = _activeMode;
            RebuildCurves();
            if (_ctx.Logger.IsEnabled(LogLevel.Information))
            {
                _ctx.Logger.LogInformation("TCU mode changed manually: {Mode} (selector={Selector}).", _activeMode, _selector);
            }
        }

        if (_overrideSm.State != _lastLoggedState)
        {
            var prevState = _lastLoggedState;
            _lastLoggedState = _overrideSm.State;
            if (_ctx.Logger.IsEnabled(LogLevel.Information))
            {
                _ctx.Logger.LogInformation(
                    "TCU state: {PrevState} -> {NewState} | G{Gear} | RPM={Rpm:F0} ({RpmPct:F0}%) | Spd={Speed:F0} km/h.",
                    prevState,
                    _overrideSm.State,
                    frame.Gear,
                    frame.Rpm,
                    frame.MaxRpm > 1f ? (frame.Rpm / frame.MaxRpm) * 100f : 0f,
                    frame.SpeedKmh);
            }
        }

        // Sync automatically with AC EVO's in-game car drive mode when the car's mode changes
        if (_settings.SyncWithGameDriveMode &&
            frame.Status == GameStatus.Live &&
            frame.IsFresh &&
            (!string.IsNullOrWhiteSpace(frame.PerformanceModeName) || frame.PerformanceModeIndex.HasValue))
        {
            var incomingName = string.IsNullOrWhiteSpace(frame.PerformanceModeName)
                ? null
                : frame.PerformanceModeName.Trim();
            var indexChanged = frame.PerformanceModeIndex != _lastGameModeIndex;
            var nameChanged = !string.Equals(incomingName, _lastGameModeName, StringComparison.Ordinal);

            // Ignore transient blanking of PerformanceModeName when the index itself has not changed
            var transientBlankName = incomingName is null && !indexChanged && _lastGameModeName is not null;

            if ((indexChanged || nameChanged) && !transientBlankName)
            {
                _lastGameModeName = incomingName;
                _lastGameModeIndex = frame.PerformanceModeIndex;

                // Infer ascending vs descending index order from explicit named modes (e.g. Temerario: 0 = CORSA, max = 3)
                if (incomingName is not null &&
                    frame.PerformanceModeIndex is { } pIdx &&
                    frame.PerformanceModeMax is { } pMax &&
                    pMax >= 2 &&
                    GameDriveModeMapper.TryMapByName(incomingName, out var namedMode))
                {
                    if ((pIdx == 0 && namedMode == TcuMode.Track) || (pIdx == pMax && namedMode == TcuMode.Comfort))
                    {
                        _inferredReverseIndexOrder = true;
                    }
                    else if ((pIdx == 0 && namedMode == TcuMode.Comfort) || (pIdx == pMax && namedMode == TcuMode.Track))
                    {
                        _inferredReverseIndexOrder = false;
                    }
                }

                var effectiveReverseOrder = _settings.ReverseGameDriveModeOrder || (_inferredReverseIndexOrder ?? false);
                if (GameDriveModeMapper.TryMap(
                        incomingName,
                        frame.PerformanceModeIndex,
                        frame.PerformanceModeMax,
                        out var syncedMode,
                        effectiveReverseOrder) &&
                    syncedMode != _activeMode)
                {
                    var prevMode = _activeMode;
                    _activeMode = syncedMode;
                    _selector = syncedMode switch
                    {
                        TcuMode.Sport => TcuSelector.S,
                        TcuMode.Track => TcuSelector.T,
                        _ => TcuSelector.D
                    };
                    _adaptive.Reset();
                    _effectiveMode = _activeMode;
                    RebuildCurves();

                    if (_ctx.Logger.IsEnabled(Microsoft.Extensions.Logging.LogLevel.Information))
                    {
                        _ctx.Logger.LogInformation(
                            "TCU drive mode synced: {PrevMode} -> {NewMode} (game='{Name}', idx={Idx}/{Max}).",
                            prevMode,
                            syncedMode,
                            incomingName ?? string.Empty,
                            frame.PerformanceModeIndex,
                            frame.PerformanceModeMax);
                    }
                }
            }
        }

        // Adaptive Mode: temporarily step up Comfort -> Sport -> Track under spirited driving
        var nextEffective = _adaptive.Evaluate(_activeMode, in frame, _settings, tick.Dt);
        if (nextEffective != _effectiveMode)
        {
            var prevEffective = _effectiveMode;
            _effectiveMode = nextEffective;
            RebuildCurves();
            if (_ctx.Logger.IsEnabled(LogLevel.Information))
            {
                _ctx.Logger.LogInformation(
                    "TCU adaptive mode: {PrevMode} -> {NewMode} (base={BaseMode}).",
                    prevEffective,
                    _effectiveMode,
                    _activeMode);
            }
        }

        if (enteredSuspended || enteredYieldH)
        {
            _executor.Abort(_ctx.Actions);
            _planner.ResetDwells();
        }

        if (_overrideSm.State == TcuState.Suspended)
        {
            _cruise.Reset();
            PublishDiagnostics(_overrideSm.State, frame, signals, TcuHoldFlags.None, isCruising: false);
            return;
        }

        var slipActive = _slipDetector.Update(in frame, in signals, _learner, _settings, tick.Dt);
        if (_slipDetector.SuspectedBadRatioGear is { } badGear)
        {
            _learner.InvalidateGear(badGear);
            _slipDetector.Reset();
            slipActive = false;
            PersistLearnedRatios();
            if (_ctx.Logger.IsEnabled(LogLevel.Warning))
            {
                _ctx.Logger.LogWarning("Invalidated stale learned gear ratio for gear {Gear}; re-learning.", badGear);
            }
        }

        var driftHold = _slipDetector.IsDriftHold;
        if (driftHold != _lastLoggedDriftHold)
        {
            _lastLoggedDriftHold = driftHold;
            if (_ctx.Logger.IsEnabled(LogLevel.Information))
            {
                _ctx.Logger.LogInformation(
                    "TCU drift hold: {State} | G{Gear} | Slip={BodySlip:+0.0;-0.0;0.0}deg | Spd={Speed:F0} km/h.",
                    driftHold ? "ON" : "OFF",
                    frame.Gear,
                    frame.BodySlipDeg ?? 0f,
                    frame.SpeedKmh);
            }
        }

        var rearLocking = SlipDetector.IsRearLocking(in frame, _settings);

        if (_learner.Update(in frame, signals.RpmDot, slipActive, tick.Time, tick.Dt))
        {
            PersistLearnedRatios();
            _cachedLearnedRatios = _learner.Snapshot();
            _lastRatiosSnapshotTime = tick.Time;
        }

        var profile = _settings.GetProfile(_effectiveMode);
        var holdFlags = _holds.Update(in frame, in signals, profile, slipActive, driftHold, tick.Time, tick.Dt);
        var isCruising = isAuto && _cruise.Update(_effectiveMode, in frame, in signals, slipActive, _settings, tick.Dt);

        if (isAuto)
        {
            _planner.ResetManualDwells();
            var kickdownSteps = _kickdown.Evaluate(
                in frame,
                in signals,
                profile,
                _settings,
                _learner,
                tick.Time,
                _executor.LastShiftTime);

            var plannerInput = new PlannerInput
            {
                Time = tick.Time,
                Dt = tick.Dt,
                Frame = frame,
                Signals = signals,
                Settings = _settings,
                Profile = profile,
                Curves = _curves,
                Learner = _learner,
                ExecutorBusy = _executor.IsBusy || _executor.IsSuspended(tick.Time),
                LastShiftTime = _executor.LastShiftTime,
                LastUpshiftTime = _executor.LastUpshiftTime,
                MaxGear = _learner.MaxGear,
                Holds = holdFlags,
                SlipActive = slipActive,
                DriftHold = driftHold,
                KickdownSteps = kickdownSteps,
                Selector = _selector,
                RearLocking = rearLocking,
                IsCruising = isCruising,
                EffectiveMode = _effectiveMode
            };

            var decision = _planner.Evaluate(in plannerInput);
            if (_planner.UnsafeReverseRequested && tick.Time - _lastReverseWarnTime >= 2.0)
            {
                _lastReverseWarnTime = tick.Time;
                _ctx.Diagnostics.Notify(
                    NotificationLevel.Warning,
                    "Cannot select Reverse unless speed < 3 km/h and brake >= 20%.");
            }

            if (decision.Kind != ShiftDecisionKind.None)
            {
                _lastDecision = decision;
                if (_executor.TryStart(decision, frame.Gear, tick.Time, _settings, _ctx.Actions))
                {
                    LogShiftStarted(decision, in frame, holdFlags);
                }
            }
        }
        else
        {
            _cruise.Reset();

            var manualInput = new PlannerInput
            {
                Time = tick.Time,
                Dt = tick.Dt,
                Frame = frame,
                Signals = signals,
                Settings = _settings,
                Profile = profile,
                Curves = _curves,
                Learner = _learner,
                ExecutorBusy = _executor.IsBusy || _executor.IsSuspended(tick.Time),
                LastShiftTime = _executor.LastShiftTime,
                LastUpshiftTime = _executor.LastUpshiftTime,
                MaxGear = _learner.MaxGear,
                Holds = holdFlags,
                SlipActive = slipActive,
                DriftHold = driftHold,
                KickdownSteps = 0,
                Selector = _selector,
                RearLocking = rearLocking,
                IsCruising = false,
                EffectiveMode = _effectiveMode
            };

            ShiftDecision protectiveDecision = ShiftDecision.None();
            if (_overrideSm.State == TcuState.ManualTemp)
            {
                // Temporary paddle override: redline upshift + any-speed anti-lug without interrupting override timer
                protectiveDecision = _planner.EvaluateManualTempProtection(in manualInput);
            }
            else if (_overrideSm.State == TcuState.ManualLocked && _settings.ManualLockedAntiStallEnabled)
            {
                // Locked Manual is 100% pure manual by default unless user explicitly opts into anti-stall
                protectiveDecision = _planner.EvaluateManualAntiStall(in manualInput);
            }
            else
            {
                _planner.ResetDwells();
            }

            if (protectiveDecision.Kind != ShiftDecisionKind.None)
            {
                _lastDecision = protectiveDecision;
                if (_executor.TryStart(protectiveDecision, frame.Gear, tick.Time, _settings, _ctx.Actions))
                {
                    LogShiftStarted(protectiveDecision, in frame, holdFlags);
                }
            }
        }

        PublishDiagnostics(_overrideSm.State, frame, signals, holdFlags, isCruising, tick.Time);
    }

    public void Stop()
    {
        if (_ctx is not null)
        {
            _executor.Abort(_ctx.Actions);
        }
    }

    private void ReloadSettings()
    {
        if (_ctx is null)
        {
            return;
        }

        _settings = _ctx.Settings.Get<TcuSettings>(ModuleId).Clamp();

        var isFirstLoad = !_hasLoadedSettings;
        var configuredModeChanged = isFirstLoad || _settings.Mode != _lastConfiguredMode;
        var syncToggledOn = !isFirstLoad && _settings.SyncWithGameDriveMode && !_lastSyncWithGameDriveMode;
        var reverseOrderChanged = !isFirstLoad && _settings.ReverseGameDriveModeOrder != _lastReverseGameDriveModeOrder;

        _hasLoadedSettings = true;
        _lastConfiguredMode = _settings.Mode;
        _lastSyncWithGameDriveMode = _settings.SyncWithGameDriveMode;
        _lastReverseGameDriveModeOrder = _settings.ReverseGameDriveModeOrder;

        // Only reset runtime active mode on initial load or when the user explicitly changed the configured Mode.
        // Background car-profile saves (e.g. learned gear ratios or FFB stats) also trigger OnSettingsChanged()
        // and MUST NOT clobber the active in-game synced drive mode (e.g. Track -> Comfort).
        if (configuredModeChanged)
        {
            _activeMode = _settings.Mode;
            _effectiveMode = _activeMode;
            _adaptive.Reset();
            _selector = _activeMode switch
            {
                TcuMode.Sport => TcuSelector.S,
                TcuMode.Track => TcuSelector.T,
                _ => TcuSelector.D
            };
        }

        if (isFirstLoad || syncToggledOn || reverseOrderChanged)
        {
            _lastGameModeName = null;
            _lastGameModeIndex = null;
        }

        RebuildCurves();
    }

    private void RebuildCurves()
    {
        var profile = _settings.GetProfile(_effectiveMode);
        _curves = profile.CreateEffectiveCurves(Math.Min(0.98f, _settings.ROverRev + 0.03f), _ctx?.Logger);
    }

    private void PersistLearnedRatios()
    {
        if (_ctx is null)
        {
            return;
        }

        var ratios = _learner.ExportValidRatios();
        var obj = new JsonObject();
        foreach (var kvp in ratios)
        {
            obj[kvp.Key.ToString()] = kvp.Value;
        }

        _ctx.SettingsWriter.SetCarValue(ModuleId, "learnedRatios", obj);
    }

    private void LogShiftStarted(ShiftDecision decision, in TelemetryFrame frame, TcuHoldFlags holds)
    {
        if (_ctx is null || !_ctx.Logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        var delta = decision.Kind == ShiftDecisionKind.Up ? decision.Steps : -decision.Steps;
        var targetGear = frame.Gear + delta;
        _ctx.Logger.LogInformation(
            "TCU shift: G{FromGear} -> G{ToGear} ({Reason} x{Steps}) | {Mode}/{State} | RPM={Rpm:F0} ({RpmPct:F0}%, eff={EffPct:F0}%) | Thr={Thr:F0}% Brk={Brk:F0}% | Spd={Speed:F0} km/h | Holds={Holds}",
            frame.Gear,
            targetGear,
            decision.Reason,
            decision.Steps,
            _effectiveMode,
            _overrideSm.State,
            frame.Rpm,
            _planner.LastR * 100f,
            _planner.LastREff * 100f,
            frame.Throttle * 100f,
            frame.Brake * 100f,
            frame.SpeedKmh,
            holds);
    }

    private void PublishDiagnostics(
        TcuState state,
        TelemetryFrame frame,
        ConditionedSignals signals,
        TcuHoldFlags holds,
        bool isCruising,
        double time = 0.0)
    {
        if (time - _lastRatiosSnapshotTime >= 0.25 || double.IsNegativeInfinity(_lastRatiosSnapshotTime))
        {
            _cachedLearnedRatios = _learner.Snapshot();
            _lastRatiosSnapshotTime = time;
        }

        _ctx?.Diagnostics.Publish(new TcuDiagnostics(
            State: state,
            Mode: _effectiveMode,
            Selector: _selector,
            Gear: frame.Gear,
            ExpectedGear: _executor.IsPending ? _executor.ExpectedGear : frame.Gear,
            RpmRatio: _planner.LastR,
            EffectiveRpmRatio: _planner.LastREff,
            Load: signals.Load,
            UpThreshold: _planner.LastUpThreshold,
            DownThreshold: _planner.LastDownThreshold,
            ProjectedUp: _planner.LastProjUp,
            ProjectedDown: _planner.LastProjDown,
            ActiveHolds: holds,
            LearnedRatios: _cachedLearnedRatios,
            LastDecision: _lastDecision,
            ShiftCount: _executor.ShiftCount,
            LastShiftTime: _executor.LastShiftTime,
            IsCruising: isCruising,
            IsRaceCarAutoDetected: _isRaceCarDetected,
            CurrentCarName: _currentCarDisplayName,
            ManualRemainingSec: _overrideSm.GetManualRemainingSeconds(time),
            ManualTimeoutSec: _settings.ManualTimeoutSeconds));
    }
}
