using EvoCompanion.Core.Util;
using Xunit;

namespace EvoCompanion.Core.Tests.Util;

public sealed class EmaTests
{
    [Fact]
    public void Update_FirstSample_InitializesDirectly()
    {
        var ema = new Ema(0.15);
        Assert.False(ema.IsInitialized);

        var result = ema.Update(0.75, 0.01);

        Assert.True(ema.IsInitialized);
        Assert.Equal(0.75, result, 6);
    }

    [Fact]
    public void Update_ZeroDt_DoesNotChangeValue()
    {
        var ema = new Ema(0.15);
        ema.Update(0.5, 0.01);

        var result = ema.Update(1.0, 0.0);

        Assert.Equal(0.5, result, 6);
    }

    [Fact]
    public void Update_StepResponseAtTau_ReachesOneMinusInvE()
    {
        var ema = new Ema(0.2);
        ema.Update(0.0, 0.01);

        var result = ema.Update(1.0, 0.2);
        var expected = 1.0 - Math.Exp(-1.0);

        Assert.Equal(expected, result, 6);
    }

    [Fact]
    public void Constructor_NonPositiveTau_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Ema(0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Ema(-0.1));
    }

    [Fact]
    public void Reset_ClearsInitialization()
    {
        var ema = new Ema(0.1);
        ema.Update(0.8, 0.01);
        ema.Reset();

        Assert.False(ema.IsInitialized);
        Assert.Equal(0.2, ema.Update(0.2, 0.01), 6);
    }
}
