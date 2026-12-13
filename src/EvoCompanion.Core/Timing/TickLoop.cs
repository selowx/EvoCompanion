using System.Diagnostics;

namespace EvoCompanion.Core.Timing;

public sealed class TickLoop
{
    private readonly ITickTimer _timer;
    private readonly IClock _clock;
    private readonly double _hz;
    private readonly TimeSpan _interval;
    private readonly Action _tick;

    private double _actualHz;
    private double _maxTickDurationSeconds;
    private long _tickCount;

    public TickLoop(ITickTimer timer, IClock clock, double hz, Action tick)
    {
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        if (hz <= 0 || double.IsNaN(hz) || double.IsInfinity(hz))
        {
            throw new ArgumentOutOfRangeException(nameof(hz), "Tick rate must be positive.");
        }

        _hz = hz;
        _interval = TimeSpan.FromSeconds(1.0 / hz);
        _tick = tick ?? throw new ArgumentNullException(nameof(tick));
    }

    public double TargetHz => _hz;
    public double ActualHz => Volatile.Read(ref _actualHz);
    public double MaxTickDurationSeconds => Volatile.Read(ref _maxTickDurationSeconds);
    public long TickCount => Volatile.Read(ref _tickCount);

    public void Run(CancellationToken ct)
    {
        var lastTickClock = _clock.Now;
        var hasLast = false;

        while (!ct.IsCancellationRequested)
        {
            if (!_timer.WaitNext(_interval, ct))
            {
                break;
            }

            ExecuteOneTick(ref lastTickClock, ref hasLast);
        }
    }

    public void RunTicks(int count)
    {
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        var lastTickClock = _clock.Now;
        var hasLast = false;

        for (var i = 0; i < count; i++)
        {
            if (!_timer.WaitNext(_interval, CancellationToken.None))
            {
                break;
            }

            ExecuteOneTick(ref lastTickClock, ref hasLast);
        }
    }

    public void ResetStats()
    {
        Volatile.Write(ref _maxTickDurationSeconds, 0.0);
    }

    private void ExecuteOneTick(ref double lastTickClock, ref bool hasLast)
    {
        var now = _clock.Now;
        if (hasLast)
        {
            var elapsed = now - lastTickClock;
            if (elapsed > 1e-6)
            {
                var instHz = 1.0 / elapsed;
                var prev = Volatile.Read(ref _actualHz);
                var smoothed = prev <= 0.0 ? instHz : prev + 0.1 * (instHz - prev);
                Volatile.Write(ref _actualHz, smoothed);
            }
        }

        lastTickClock = now;
        hasLast = true;

        var startTs = Stopwatch.GetTimestamp();
        _tick();
        var duration = Stopwatch.GetElapsedTime(startTs).TotalSeconds;

        var currentMax = Volatile.Read(ref _maxTickDurationSeconds);
        if (duration > currentMax)
        {
            Volatile.Write(ref _maxTickDurationSeconds, duration);
        }

        Interlocked.Increment(ref _tickCount);
    }
}
