using EvoCompanion.Core.Util;
using Xunit;

namespace EvoCompanion.Core.Tests.Util;

public sealed class PiecewiseLinearTests
{
    [Fact]
    public void Evaluate_AtBreakpointsAndMidpoints_InterpolatesLinearly()
    {
        var curve = new PiecewiseLinear([0f, 0.5f, 1.0f], [0.2f, 0.6f, 1.0f]);

        Assert.Equal(0.2f, curve.Evaluate(0f), 5);
        Assert.Equal(0.4f, curve.Evaluate(0.25f), 5);
        Assert.Equal(0.6f, curve.Evaluate(0.5f), 5);
        Assert.Equal(0.8f, curve.Evaluate(0.75f), 5);
        Assert.Equal(1.0f, curve.Evaluate(1.0f), 5);
    }

    [Fact]
    public void Evaluate_OutOfRange_ClampsAtEnds()
    {
        var curve = new PiecewiseLinear([0f, 1f], [0.3f, 0.9f]);

        Assert.Equal(0.3f, curve.Evaluate(-5f), 5);
        Assert.Equal(0.9f, curve.Evaluate(10f), 5);
    }

    [Fact]
    public void Constructor_NonStrictlyIncreasingXs_Throws()
    {
        Assert.Throws<ArgumentException>(() => new PiecewiseLinear([0f, 0.5f, 0.5f], [1f, 2f, 3f]));
        Assert.Throws<ArgumentException>(() => new PiecewiseLinear([0f, 0.6f, 0.4f], [1f, 2f, 3f]));
    }

    [Fact]
    public void Constructor_MismatchedOrEmptyArrays_Throws()
    {
        Assert.Throws<ArgumentException>(() => new PiecewiseLinear([], []));
        Assert.Throws<ArgumentException>(() => new PiecewiseLinear([0f, 1f], [0.5f]));
    }
}
