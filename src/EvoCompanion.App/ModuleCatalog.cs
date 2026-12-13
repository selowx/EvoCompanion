using EvoCompanion.Core.Modules;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.App;

public sealed class ModuleCatalog
{
    private readonly List<ModuleRegistration> _registrations = [];

    public IReadOnlyList<ModuleRegistration> Registrations => _registrations;

    public ModuleCatalog Add<TModule, TUiFactory>()
        where TModule : IModule, new()
        where TUiFactory : IModuleUiFactory, new()
    {
        _registrations.Add(new ModuleRegistration(
            static () => new TModule(),
            static () => new TUiFactory()));
        return this;
    }

    public static ModuleCatalog CreateDefault()
    {
        var catalog = new ModuleCatalog();
        // Modules will be registered here as they arrive in M12 (TCU), M13 (Blinker), M14 (FFB).
        return catalog;
    }
}
