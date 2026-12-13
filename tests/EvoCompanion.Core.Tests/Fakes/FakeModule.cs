using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Core.Tests.Fakes;

public sealed class FakeModule : IModule
{
    private readonly Action<IModuleRegistrar>? _onRegister;

    public FakeModule(string id, Action<IModuleRegistrar>? onRegister = null)
    {
        Descriptor = new ModuleDescriptor(id, id, new Version(1, 0), "Fake module");
        _onRegister = onRegister;
    }

    public ModuleDescriptor Descriptor { get; }
    public IModuleContext? Context { get; private set; }
    public List<string> CallLog { get; } = [];
    public List<double> Dts { get; } = [];
    public List<List<LogicalInputEvent>> ReceivedInputs { get; } = [];
    public List<List<ActionFeedback>> ReceivedFeedback { get; } = [];
    public List<int> HighRateCounts { get; } = [];
    public Action<TickContext>? OnTickCallback { get; set; }
    public bool ThrowOnTick { get; set; }
    public bool Stopped { get; private set; }

    public void Register(IModuleRegistrar registrar)
    {
        _onRegister?.Invoke(registrar);
    }

    public void Start(IModuleContext context)
    {
        Context = context;
        CallLog.Add("Start");
    }

    public void OnSessionChanged(SessionInfo session)
    {
        CallLog.Add($"Session:{session.CarId}");
    }

    public void OnSettingsChanged()
    {
        CallLog.Add("Settings");
    }

    public void OnTick(in TickContext tick)
    {
        CallLog.Add("Tick");
        Dts.Add(tick.Dt);
        ReceivedInputs.Add([.. tick.Inputs]);
        ReceivedFeedback.Add([.. tick.Feedback]);
        HighRateCounts.Add(tick.HighRate.Count);

        if (ThrowOnTick)
        {
            throw new InvalidOperationException("Boom from fake module");
        }

        OnTickCallback?.Invoke(tick);
    }

    public void Stop()
    {
        Stopped = true;
        CallLog.Add("Stop");
        Context?.Actions.ReleaseAll();
    }
}
