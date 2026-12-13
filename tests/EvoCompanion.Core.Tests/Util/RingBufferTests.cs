using EvoCompanion.Core.Util;
using Xunit;

namespace EvoCompanion.Core.Tests.Util;

public sealed class RingBufferTests
{
    [Fact]
    public void Indexer_ReturnsNewestFirst()
    {
        var rb = new RingBuffer<int>(4);
        rb.Add(10);
        rb.Add(20);
        rb.Add(30);

        Assert.Equal(3, rb.Count);
        Assert.Equal(30, rb[0]);
        Assert.Equal(20, rb[1]);
        Assert.Equal(10, rb[2]);
    }

    [Fact]
    public void Add_OverCapacity_OverwritesOldest()
    {
        var rb = new RingBuffer<int>(3);
        rb.Add(1);
        rb.Add(2);
        rb.Add(3);
        rb.Add(4);
        rb.Add(5);

        Assert.Equal(3, rb.Count);
        Assert.Equal(5, rb[0]);
        Assert.Equal(4, rb[1]);
        Assert.Equal(3, rb[2]);
    }

    [Fact]
    public void Indexer_EmptyOrOutOfRange_Throws()
    {
        var rb = new RingBuffer<int>(2);
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = rb[0]);

        rb.Add(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = rb[1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = rb[-1]);
    }

    [Fact]
    public void Clear_ResetsCount()
    {
        var rb = new RingBuffer<int>(2);
        rb.Add(1);
        rb.Add(2);
        rb.Clear();

        Assert.Equal(0, rb.Count);
    }
}
