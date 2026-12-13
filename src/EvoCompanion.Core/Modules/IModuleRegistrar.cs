using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Input;

namespace EvoCompanion.Core.Modules;

public interface IModuleRegistrar
{
    void DeclareInput(LogicalInputDef def);
    void DeclareAction(LogicalActionDef def);
    void DeclareSettings<T>(string section) where T : class, new();
    void RequestHighRateSamples();
}
