using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Timing;
using EvoCompanion.Input.Windows;

namespace EvoCompanion.App.Services;

public sealed class ModuleThreadService : IDisposable
{
    private readonly ModuleHost _host;
    private readonly IClock _clock;
    private readonly HighResolutionTickTimer _timer;
    private readonly TickLoop _loop;

    private CancellationTokenSource? _cts;
    private Thread? _thread;
    private bool _disposed;

    public ModuleThreadService(ModuleHost host, IClock clock, double tickHz)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _timer = new HighResolutionTickTimer();
        _loop = new TickLoop(_timer, _clock, tickHz, _host.Tick);
    }

    public double ActualHz => _loop.ActualHz;
    public double MaxTickMs => _loop.MaxTickDurationSeconds * 1000.0;
    public long TickCount => _loop.TickCount;

    public void Start()
    {
        if (_disposed || _thread is not null)
        {
            return;
        }

        _host.StartAll();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _thread = new Thread(() => _loop.Run(ct))
        {
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
            Name = "EvoCompanion.ModuleThread"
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
        _host.StopAll();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _timer.Dispose();
    }
}
