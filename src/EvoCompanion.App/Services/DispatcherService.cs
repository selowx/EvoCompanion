using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Actions.Gates;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Timing;
using EvoCompanion.Input.Windows;
using EvoCompanion.Input.Windows.Output;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.App.Services;

public sealed class DispatcherService : IDisposable
{
    public const string KillSwitchInputId = "core.kill_switch";
    public const string MasterToggleInputId = "core.master_toggle";

    private readonly CompositeEmitter _emitter;
    private readonly ActionDispatcher _dispatcher;
    private readonly DispatcherRunner _runner;
    private readonly MasterEnableGate _masterGate;
    private readonly KillSwitchGate _killGate;

    public DispatcherService(
        IClock clock,
        TelemetryHub hub,
        Func<IReadOnlyList<int>> gamePidProvider,
        AppSettings appSettings,
        BindingsFile bindings,
        IReadOnlyDictionary<string, LogicalActionDef> actionDefs,
        ILogger<DispatcherService> logger)
    {
        _emitter = CompositeEmitter.CreateDefault(logger);
        _masterGate = new MasterEnableGate(appSettings.MasterEnableOnStart);
        _killGate = new KillSwitchGate();

        var fgProbe = new Win32ForegroundProbe(gamePidProvider);
        var gates = new IActionGate[]
        {
            _masterGate,
            _killGate,
            new GameLiveGate(hub),
            new ForegroundGate(fgProbe)
        };

        _dispatcher = new ActionDispatcher(clock, _emitter, gates, bindings.Actions, actionDefs, _killGate);
        _runner = new DispatcherRunner(_dispatcher, new HighResolutionTickTimer(), 1000.0);
    }

    public ActionDispatcher Dispatcher => _dispatcher;
    public bool IsVJoyAvailable => _emitter.IsVJoyAvailable;
    public long DroppedCount => _dispatcher.DroppedCount;

    public bool MasterEnabled
    {
        get => _masterGate.Enabled;
        set => _masterGate.Enabled = value;
    }

    public bool KillSwitchEngaged => _killGate.Engaged;

    public void ToggleKillSwitch() => _killGate.Toggle();
    public void EngageKillSwitch() => _killGate.Engage();
    public void DisengageKillSwitch() => _killGate.Disengage();

    public void HandleCoreInput(in LogicalInputEvent ev)
    {
        if (ev.Type != LogicalInputEventType.Pressed)
        {
            return;
        }

        if (string.Equals(ev.Id, KillSwitchInputId, StringComparison.Ordinal))
        {
            _killGate.Toggle();
        }
        else if (string.Equals(ev.Id, MasterToggleInputId, StringComparison.Ordinal))
        {
            _masterGate.Enabled = !_masterGate.Enabled;
        }
    }

    public void UpdateBindings(BindingsFile bindings)
    {
        _dispatcher.UpdateBindings(bindings.Actions);
    }

    public void Start() => _runner.Start();
    public void Stop() => _runner.Stop();
    public void ReleaseAll() => _dispatcher.ReleaseAll();

    public void Dispose()
    {
        _runner.Dispose();
        _dispatcher.Dispose();
        _emitter.Dispose();
    }
}
