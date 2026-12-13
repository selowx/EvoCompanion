using EvoCompanion.Core.Timing;

namespace EvoCompanion.Core.Actions;

public sealed class DispatcherRunner : IDisposable
{
    private readonly ActionDispatcher _dispatcher;
    private readonly ITickTimer _timer;
    private readonly TimeSpan _interval;

    private CancellationTokenSource? _cts;
    private Thread? _thread;
    private bool _disposed;

    public DispatcherRunner(ActionDispatcher dispatcher, ITickTimer timer, double pumpHz = 1000.0)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        if (pumpHz <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pumpHz));
        }

        _interval = TimeSpan.FromSeconds(1.0 / pumpHz);
    }

    public bool IsRunning => _thread is { IsAlive: true };

    public void Start()
    {
        if (_disposed || _thread is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _thread = new Thread(() => RunLoop(ct))
        {
            IsBackground = true,
            Name = "EvoCompanion.ActionDispatcher"
        };
        _thread.Start();
    }

    public void Stop()
    {
        if (_cts is null)
        {
            return;
        }

        _cts.Cancel();
        _thread?.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        _cts.Dispose();
        _cts = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _dispatcher.ReleaseAll();
        _timer.Dispose();
    }

    private void RunLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            _dispatcher.Pump();
            if (!_timer.WaitNext(_interval, ct))
            {
                break;
            }
        }
    }
}
