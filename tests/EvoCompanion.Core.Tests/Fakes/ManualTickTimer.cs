using EvoCompanion.Core.Timing;

namespace EvoCompanion.Core.Tests.Fakes;

public sealed class ManualTickTimer(ManualClock clock) : ITickTimer
{
    public int WaitCount { get; private set; }

    public bool WaitNext(TimeSpan interval, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return false;
        }

        WaitCount++;
        clock.Advance(interval.TotalSeconds);
        return true;
    }

    public void Dispose()
    {
    }
}
