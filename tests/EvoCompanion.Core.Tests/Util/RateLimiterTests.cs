using EvoCompanion.Core.Util;
using Xunit;

namespace EvoCompanion.Core.Tests.Util;

public sealed class RateLimiterTests
{
    [Fact]
    public void TryAcquire_FirstCall_AlwaysSucceeds()
    {
        var rl = new RateLimiter(0.05);
        Assert.True(rl.TryAcquire(0.0));
    }

    [Fact]
    public void TryAcquire_WithinMinInterval_RejectsUntilElapsed()
    {
        var rl = new RateLimiter(0.05);
        Assert.True(rl.TryAcquire(1.00));
        Assert.False(rl.TryAcquire(1.02));
        Assert.False(rl.TryAcquire(1.049));
        Assert.True(rl.TryAcquire(1.05));
    }

    [Fact]
    public void Reset_AllowsImmediateAcquire()
    {
        var rl = new RateLimiter(1.0);
        Assert.True(rl.TryAcquire(1.0));
        Assert.False(rl.TryAcquire(1.1));
        rl.Reset();
        Assert.True(rl.TryAcquire(1.1));
    }
}
