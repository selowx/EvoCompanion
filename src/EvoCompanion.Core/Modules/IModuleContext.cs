using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Config;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Core.Modules;

public interface IModuleContext
{
    IActionSink Actions { get; }
    IDiagnosticsSink Diagnostics { get; }
    ISettingsView Settings { get; }
    ISettingsWriter SettingsWriter { get; }
    ILogger Logger { get; }
}
