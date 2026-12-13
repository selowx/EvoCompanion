using EvoCompanion.Core.Tests.Fakes;
using EvoCompanion.Core.Timing;
using Xunit;

namespace EvoCompanion.Core.Tests.Timing;

public sealed class TickLoopTests
{
    [Fact]
    public void RunTicks_AdvancesDeterministicallyAndMeasuresHz()
    {
        var clock = new ManualClock();
        var timer = new ManualTickTimer(clock);
        var ticks = 0;

        var loop = new TickLoop(timer, clock, 100.0, () => ticks++);
        loop.RunTicks(50);

        Assert.Equal(50, ticks);
        Assert.Equal(50, loop.TickCount);
        Assert.Equal(0.5, clock.Now, 6);
        Assert.InRange(loop.ActualHz, 99.0, 101.0);
    }

    [Fact]
    public void Run_RespectsCancellationToken()
    {
        var clock = new ManualClock();
        var timer = new ManualTickTimer(clock);
        using var cts = new CancellationTokenSource();
        var ticks = 0;

        var loop = new TickLoop(timer, clock, 60.0, () =>
        {
            ticks++;
            if (ticks >= 5)
            {
                cts.Cancel();
            }
        });

        loop.Run(cts.Token);

        Assert.Equal(5, ticks);
    }
}
