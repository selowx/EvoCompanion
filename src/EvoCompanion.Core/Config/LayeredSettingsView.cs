using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Core.Config;

public sealed class LayeredSettingsView : ISettingsView
{
    private readonly Func<JsonObject?> _globalModulesProvider;
    private readonly Func<JsonObject?> _carModulesProvider;
    private readonly ILogger? _logger;
    private readonly object _sync = new();
    private readonly Dictionary<(string Section, Type TargetType), object> _cache = new();

    private int _version;

    public LayeredSettingsView(
        Func<JsonObject?> globalModulesProvider,
        Func<JsonObject?> carModulesProvider,
        ILogger? logger = null)
    {
        _globalModulesProvider = globalModulesProvider ?? throw new ArgumentNullException(nameof(globalModulesProvider));
        _carModulesProvider = carModulesProvider ?? throw new ArgumentNullException(nameof(carModulesProvider));
        _logger = logger;
    }

    public int Version => Volatile.Read(ref _version);

    public void Invalidate()
    {
        lock (_sync)
        {
            _cache.Clear();
            Interlocked.Increment(ref _version);
        }
    }

    public T Get<T>(string section) where T : class, new()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        var key = (section, typeof(T));

        lock (_sync)
        {
            if (_cache.TryGetValue(key, out var cached) && cached is T typed)
            {
                return typed;
            }

            var defaultsObj = SettingsLayering.ToJsonObject(new T());
            var globalSection = _globalModulesProvider()?[section] as JsonObject;
            var carSection = _carModulesProvider()?[section] as JsonObject;
            var merged = SettingsLayering.DeepMerge(defaultsObj, globalSection, carSection);

            T resolved;
            try
            {
                resolved = merged.Deserialize<T>(JsonConfigStore.DefaultOptions) ?? new T();
            }
            catch (JsonException ex)
            {
                _logger?.LogWarning(ex, "Failed to deserialize layered settings section '{Section}'; using defaults.", section);
                resolved = new T();
            }

            _cache[key] = resolved;
            return resolved;
        }
    }
}
