using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace EvoCompanion.App.Logging;

public sealed class InMemoryLogSink : ILogEventSink
{
    public const int MaxEntries = 500;

    private readonly ConcurrentQueue<string> _entries = new();
    private int _count;
    private long _version;

    public long Version => Volatile.Read(ref _version);

    public void Emit(LogEvent logEvent)
    {
        var line = $"[{logEvent.Timestamp:HH:mm:ss}] [{logEvent.Level}] {logEvent.RenderMessage()}";
        if (logEvent.Exception is not null)
        {
            line += $" | {logEvent.Exception.GetType().Name}: {logEvent.Exception.Message}";
        }

        _entries.Enqueue(line);
        var count = Interlocked.Increment(ref _count);
        while (count > MaxEntries)
        {
            if (_entries.TryDequeue(out _))
            {
                count = Interlocked.Decrement(ref _count);
            }
            else
            {
                break;
            }
        }

        Interlocked.Increment(ref _version);
    }

    public IReadOnlyList<string> Snapshot() => _entries.ToArray();
}
