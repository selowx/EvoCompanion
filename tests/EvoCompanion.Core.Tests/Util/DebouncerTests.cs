using EvoCompanion.Core.Util;
using Xunit;

namespace EvoCompanion.Core.Tests.Util;

public sealed class DebouncerTests
{
    [Fact]
    public void Update_ShortGlitch_DoesNotFlipState()
    {
        var d = new Debouncer(0.10);
        Assert.False(d.Update(true, 0.00));
        Assert.False(d.Update(true, 0.05));
        Assert.False(d.Update(false, 0.08));
        Assert.False(d.Update(true, 0.12));
    }

    [Fact]
    public void Update_HeldPastStableSeconds_FlipsState()
    {
        var d = new Debouncer(0.10);
        Assert.False(d.Update(true, 1.00));
        Assert.False(d.Update(true, 1.09));
        Assert.True(d.Update(true, 1.10));
    }

    [Fact]
    public void Reset_RestoresGivenState()
    {
        var d = new Debouncer(0.05);
        d.Update(true, 0.0);
        d.Update(true, 0.06);
        Assert.True(d.State);

        d.Reset(false);
        Assert.False(d.State);
    }
}
