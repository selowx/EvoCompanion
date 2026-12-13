using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Config;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Core.Modules;

public sealed class ModuleContext : IModuleContext
{
    public ModuleContext(
        IActionSink actions,
        IDiagnosticsSink diagnostics,
        ISettingsView settings,
        ISettingsWriter settingsWriter,
        ILogger logger)
    {
        Actions = actions ?? throw new ArgumentNullException(nameof(actions));
        Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        SettingsWriter = settingsWriter ?? throw new ArgumentNullException(nameof(settingsWriter));
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public IActionSink Actions { get; }
    public IDiagnosticsSink Diagnostics { get; }
    public ISettingsView Settings { get; }
    public ISettingsWriter SettingsWriter { get; }
    public ILogger Logger { get; }
}
