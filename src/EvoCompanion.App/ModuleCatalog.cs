using EvoCompanion.Core.Modules;
using EvoCompanion.Modules.Blinker;
using EvoCompanion.Modules.Blinker.UI;
using EvoCompanion.Modules.Ffb;
using EvoCompanion.Modules.Ffb.UI;
using EvoCompanion.Modules.Tcu;
using EvoCompanion.Modules.Tcu.UI;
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
        catalog.Add<TcuModule, TcuUiFactory>();
        catalog.Add<BlinkerModule, BlinkerUiFactory>();
        catalog.Add<FfbModule, FfbUiFactory>();
        return catalog;
    }
}
