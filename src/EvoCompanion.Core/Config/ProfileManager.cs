using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Core.Config;

public sealed class ProfileManager : ISettingsWriter, IDisposable
{
    private readonly IConfigStore _store;
    private readonly TimeSpan _debounceDelay;
    private readonly ILogger? _logger;
    private readonly object _sync = new();
    private readonly Timer _saveTimer;

    private CarProfile? _current;
    private bool _dirty;
    private bool _disposed;

    public ProfileManager(
        IConfigStore store,
        TimeSpan? debounceDelay = null,
        ILogger? logger = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _debounceDelay = debounceDelay ?? TimeSpan.FromSeconds(1);
        _logger = logger;
        _saveTimer = new Timer(OnTimerElapsed, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public CarProfile? CurrentProfile
    {
        get
        {
            lock (_sync)
            {
                return _current;
            }
        }
    }

    public event Action<CarProfile>? ProfileChanged;
    public event Action? CarSettingsMutated;

    public CarProfile LoadOrCreate(string rawCarId)
    {
        CarProfile loaded;
        lock (_sync)
        {
            FlushLocked();

            var carId = CarIdNormalizer.Normalize(rawCarId);
            var relPath = GetProfilePath(carId);
            var exists = _store is JsonConfigStore jcs && jcs.Exists(relPath);

            loaded = _store.Load<CarProfile>(relPath);
            if (!exists || !string.Equals(loaded.CarId, carId, StringComparison.Ordinal))
            {
                loaded = loaded with
                {
                    SchemaVersion = loaded.SchemaVersion <= 0 ? 1 : loaded.SchemaVersion,
                    CarId = carId,
                    Modules = loaded.Modules ?? new JsonObject()
                };
                _store.Save(relPath, loaded);
            }

            _current = loaded;
            _dirty = false;
        }

        ProfileChanged?.Invoke(loaded);
        return loaded;
    }

    public void SetCarValue(string section, string key, JsonNode? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        lock (_sync)
        {
            if (_current is null)
            {
                _logger?.LogWarning("Ignoring SetCarValue({Section}.{Key}) because no car profile is active.", section, key);
                return;
            }

            if (_current.Modules[section] is not JsonObject sectionObj)
            {
                sectionObj = new JsonObject();
                _current.Modules[section] = sectionObj;
            }

            sectionObj[key] = value?.DeepClone();
            _dirty = true;
            if (!_disposed)
            {
                _saveTimer.Change(_debounceDelay, Timeout.InfiniteTimeSpan);
            }
        }

        CarSettingsMutated?.Invoke();
    }

    public void SetCarSection(string section, JsonObject sectionValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        ArgumentNullException.ThrowIfNull(sectionValue);

        lock (_sync)
        {
            if (_current is null)
            {
                return;
            }

            _current.Modules[section] = sectionValue.DeepClone();
            _dirty = true;
            if (!_disposed)
            {
                _saveTimer.Change(_debounceDelay, Timeout.InfiniteTimeSpan);
            }
        }

        CarSettingsMutated?.Invoke();
    }

    public void Flush()
    {
        lock (_sync)
        {
            FlushLocked();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _saveTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            FlushLocked();
        }

        _saveTimer.Dispose();
    }

    public static string GetProfilePath(string normalizedCarId) => Path.Combine("cars", $"{normalizedCarId}.json");

    private void OnTimerElapsed(object? state)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            FlushLocked();
        }
    }

    private void FlushLocked()
    {
        if (!_dirty || _current is null)
        {
            return;
        }

        _saveTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _store.Save(GetProfilePath(_current.CarId), _current);
        _dirty = false;
    }
}
