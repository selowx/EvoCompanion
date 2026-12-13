using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Input;

namespace EvoCompanion.Core.Modules;

public sealed class ModuleRegistrar : IModuleRegistrar
{
    private readonly string _moduleId;
    private readonly string _requiredPrefix;
    private readonly HashSet<string> _globalInputIds;
    private readonly HashSet<string> _globalActionIds;
    private readonly HashSet<string> _globalSettingsSections;

    private readonly List<LogicalInputDef> _inputs = [];
    private readonly List<LogicalActionDef> _actions = [];
    private readonly Dictionary<string, Type> _settingsTypes = new(StringComparer.Ordinal);

    public ModuleRegistrar(
        string moduleId,
        HashSet<string> globalInputIds,
        HashSet<string> globalActionIds,
        HashSet<string> globalSettingsSections)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        _moduleId = moduleId;
        _requiredPrefix = moduleId + ".";
        _globalInputIds = globalInputIds;
        _globalActionIds = globalActionIds;
        _globalSettingsSections = globalSettingsSections;
    }

    public string ModuleId => _moduleId;
    public IReadOnlyList<LogicalInputDef> Inputs => _inputs;
    public IReadOnlyList<LogicalActionDef> Actions => _actions;
    public IReadOnlyDictionary<string, Type> SettingsTypes => _settingsTypes;
    public bool HighRateRequested { get; private set; }

    public void DeclareInput(LogicalInputDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        ValidatePrefixedId(def.Id, "input");
        if (!_globalInputIds.Add(def.Id))
        {
            throw new InvalidOperationException($"Duplicate logical input id '{def.Id}'.");
        }

        _inputs.Add(def);
    }

    public void DeclareAction(LogicalActionDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        ValidatePrefixedId(def.Id, "action");
        if (!_globalActionIds.Add(def.Id))
        {
            throw new InvalidOperationException($"Duplicate logical action id '{def.Id}'.");
        }

        _actions.Add(def);
    }

    public void DeclareSettings<T>(string section) where T : class, new()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        if (!string.Equals(section, _moduleId, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Settings section '{section}' must match module id '{_moduleId}'.",
                nameof(section));
        }

        if (!_globalSettingsSections.Add(section))
        {
            throw new InvalidOperationException($"Duplicate settings section '{section}'.");
        }

        _settingsTypes[section] = typeof(T);
    }

    public void RequestHighRateSamples()
    {
        HighRateRequested = true;
    }

    private void ValidatePrefixedId(string id, string kind)
    {
        if (string.IsNullOrWhiteSpace(id) ||
            !id.StartsWith(_requiredPrefix, StringComparison.Ordinal) ||
            id.Length == _requiredPrefix.Length)
        {
            throw new ArgumentException(
                $"Logical {kind} id '{id}' must start with '{_requiredPrefix}'.",
                nameof(id));
        }
    }
}
