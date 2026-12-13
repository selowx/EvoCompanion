using System.Diagnostics;

namespace EvoCompanion.Telemetry.AcEvo;

public sealed class GameProcessWatcher : IDisposable
{
    private readonly string[] _exeNames;
    private readonly TimeSpan _pollInterval;
    private readonly object _sync = new();
    private readonly Timer _timer;

    private int[] _activePids = [];
    private bool _running;
    private bool _disposed;

    public GameProcessWatcher(IEnumerable<string> exeNames, TimeSpan? pollInterval = null)
    {
        ArgumentNullException.ThrowIfNull(exeNames);
        _exeNames = exeNames
            .Where(static n => !string.IsNullOrWhiteSpace(n))
            .Select(static n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (_exeNames.Length == 0)
        {
            _exeNames = ["AssettoCorsaEVO"];
        }

        _pollInterval = pollInterval ?? TimeSpan.FromSeconds(1);
        _timer = new Timer(OnTick, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public bool IsRunning
    {
        get
        {
            lock (_sync)
            {
                return _running;
            }
        }
    }

    public IReadOnlyList<int> ActiveProcessIds
    {
        get
        {
            lock (_sync)
            {
                return _activePids;
            }
        }
    }

    public event Action<IReadOnlyList<int>>? Started;
    public event Action? Exited;

    public void Start()
    {
        PollOnce();
        lock (_sync)
        {
            if (!_disposed)
            {
                _timer.Change(_pollInterval, _pollInterval);
            }
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    public void PollOnce()
    {
        var pids = new List<int>(4);
        for (var i = 0; i < _exeNames.Length; i++)
        {
            Process[]? procs = null;
            try
            {
                procs = Process.GetProcessesByName(_exeNames[i]);
                for (var j = 0; j < procs.Length; j++)
                {
                    try
                    {
                        pids.Add(procs[j].Id);
                    }
                    catch
                    {
                        // Process exited mid-enumeration
                    }
                }
            }
            catch
            {
                // Ignore transient process-table errors
            }
            finally
            {
                if (procs is not null)
                {
                    for (var j = 0; j < procs.Length; j++)
                    {
                        procs[j].Dispose();
                    }
                }
            }
        }

        bool fireStarted = false;
        bool fireExited = false;
        int[] snapshot;

        lock (_sync)
        {
            var nowRunning = pids.Count > 0;
            snapshot = pids.ToArray();
            _activePids = snapshot;

            if (nowRunning && !_running)
            {
                _running = true;
                fireStarted = true;
            }
            else if (!nowRunning && _running)
            {
                _running = false;
                fireExited = true;
            }
        }

        if (fireStarted)
        {
            Started?.Invoke(snapshot);
        }
        else if (fireExited)
        {
            Exited?.Invoke();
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
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        _timer.Dispose();
    }

    private void OnTick(object? state)
    {
        PollOnce();
    }
}
