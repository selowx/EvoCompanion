using EvoCompanion.Core.Util;
using Xunit;

namespace EvoCompanion.Core.Tests.Util;

public sealed class TimedSeriesTests
{
    [Fact]
    public void ValueAt_Empty_Throws()
    {
        var ts = new TimedSeries(1.0, 16);
        Assert.False(ts.TryGetValueAt(0.0, out _));
        Assert.Throws<InvalidOperationException>(() => ts.ValueAt(0.0));
    }

    [Fact]
    public void ValueAt_BetweenSamples_InterpolatesLinearly()
    {
        var ts = new TimedSeries(1.0, 16);
        ts.Add(0.0, 0f);
        ts.Add(0.2, 1f);

        Assert.Equal(0.5f, ts.ValueAt(0.1), 5);
        Assert.Equal(0.25f, ts.ValueAt(0.05), 5);
    }

    [Fact]
    public void ValueAt_OlderThanBuffer_ReturnsOldest()
    {
        var ts = new TimedSeries(0.5, 4);
        ts.Add(1.0, 10f);
        ts.Add(1.2, 20f);
        ts.Add(1.4, 30f);

        Assert.Equal(10f, ts.ValueAt(0.0), 5);
        Assert.Equal(30f, ts.ValueAt(5.0), 5);
    }

    [Fact]
    public void Add_WrapAround_PreservesInterpolation()
    {
        var ts = new TimedSeries(0.25, 8);
        for (var i = 0; i < 30; i++)
        {
            ts.Add(i * 0.05, i * 10f);
        }

        // Newest is t=1.45 (v=290), t=1.35 should be 270
        Assert.Equal(270f, ts.ValueAt(1.35), 4);
    }
}
