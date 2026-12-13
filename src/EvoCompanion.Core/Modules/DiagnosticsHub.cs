using System.Collections.Concurrent;
using EvoCompanion.Core.Timing;

namespace EvoCompanion.Core.Modules;

public sealed class DiagnosticsHub
{
    public const int MaxNotifications = 256;

    private readonly ConcurrentDictionary<(string ModuleId, Type SnapshotType), object> _snapshots = new();
    private readonly ConcurrentQueue<NotificationMessage> _notifications = new();
    private readonly IClock? _clock;
    private int _notificationCount;

    public DiagnosticsHub(IClock? clock = null)
    {
        _clock = clock;
    }

    public void Publish<T>(string moduleId, T snapshot) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshots[(moduleId, typeof(T))] = snapshot;
    }

    public bool TryGet<T>(string moduleId, out T? snapshot) where T : class
    {
        if (_snapshots.TryGetValue((moduleId, typeof(T)), out var obj) && obj is T typed)
        {
            snapshot = typed;
            return true;
        }

        snapshot = null;
        return false;
    }

    public void Notify(string moduleId, NotificationLevel level, string text)
    {
        var ts = _clock?.Now ?? 0.0;
        _notifications.Enqueue(new NotificationMessage(moduleId, level, text, ts));
        var count = Interlocked.Increment(ref _notificationCount);
        while (count > MaxNotifications)
        {
            if (_notifications.TryDequeue(out _))
            {
                count = Interlocked.Decrement(ref _notificationCount);
            }
            else
            {
                break;
            }
        }
    }

    public int DrainNotifications(List<NotificationMessage> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var drained = 0;
        while (_notifications.TryDequeue(out var msg))
        {
            Interlocked.Decrement(ref _notificationCount);
            destination.Add(msg);
            drained++;
        }

        return drained;
    }

    public IDiagnosticsSink CreateSink(string moduleId) => new ModuleDiagnosticsSink(this, moduleId);

    private sealed class ModuleDiagnosticsSink(DiagnosticsHub hub, string moduleId) : IDiagnosticsSink
    {
        public void Publish<T>(T snapshot) where T : class => hub.Publish(moduleId, snapshot);

        public void Notify(NotificationLevel level, string text) => hub.Notify(moduleId, level, text);
    }
}
