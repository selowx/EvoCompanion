using EvoCompanion.Core.Modules;
using EvoCompanion.UI.Abstractions;

namespace EvoCompanion.App;

public sealed record ModuleRegistration(
    Func<IModule> CreateModule,
    Func<IModuleUiFactory> CreateUiFactory);
