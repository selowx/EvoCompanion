using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Core.Modules;

public interface IModule
{
    ModuleDescriptor Descriptor { get; }
    void Register(IModuleRegistrar registrar);
    void Start(IModuleContext context);
    void OnSessionChanged(SessionInfo session);
    void OnSettingsChanged();
    void OnTick(in TickContext tick);
    void Stop();
}
