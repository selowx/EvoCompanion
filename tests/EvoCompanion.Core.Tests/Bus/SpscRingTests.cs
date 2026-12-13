using EvoCompanion.Core.Bus;
using Xunit;

namespace EvoCompanion.Core.Tests.Bus;

public sealed class SpscRingTests
{
    [Fact]
    public void Constructor_NonPowerOfTwo_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpscRing<int>(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpscRing<int>(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpscRing<int>(6));
    }

    [Fact]
    public void DrainTo_EmptyRing_ReturnsZero()
    {
        var ring = new SpscRing<int>(8);
        var list = new List<int>();

        Assert.Equal(0, ring.DrainTo(list));
        Assert.Empty(list);
    }

    [Fact]
    public void TryWrite_Overflow_OverwritesOldestAndIncrementsCounter()
    {
        var ring = new SpscRing<int>(4);
        for (var i = 1; i <= 6; i++)
        {
            var val = i;
            var ok = ring.TryWrite(in val);
            Assert.Equal(i <= 4, ok);
        }

        Assert.Equal(2, ring.OverflowCount);

        var drained = new List<int>();
        ring.DrainTo(drained);

        Assert.Equal([3, 4, 5, 6], drained);
    }

    [Fact]
    public void TryWriteAndDrain_WrapAround_PreservesOrder()
    {
        var ring = new SpscRing<int>(4);
        var drained = new List<int>();

        for (var round = 0; round < 10; round++)
        {
            for (var i = 0; i < 3; i++)
            {
                var v = round * 10 + i;
                Assert.True(ring.TryWrite(in v));
            }

            drained.Clear();
            Assert.Equal(3, ring.DrainTo(drained));
            Assert.Equal([round * 10, round * 10 + 1, round * 10 + 2], drained);
        }

        Assert.Equal(0, ring.OverflowCount);
    }

    [Fact]
    public void Stress_TwoThreads_OneMillionItems_PreservesOrderWithoutLoss()
    {
        const int totalItems = 1_000_000;
        var ring = new SpscRing<int>(65536);
        var startGate = new ManualResetEventSlim(false);
        long receivedCount = 0;
        var outOfOrder = false;
        var expectedNext = 0;

        var producer = new Thread(() =>
        {
            startGate.Wait();
            for (var i = 0; i < totalItems; i++)
            {
                while (ring.Count >= ring.Capacity - 1)
                {
                    Thread.SpinWait(4);
                }

                var v = i;
                ring.TryWrite(in v);
            }
        });

        var consumer = new Thread(() =>
        {
            var batch = new List<int>(1024);
            startGate.Wait();
            while (receivedCount < totalItems)
            {
                batch.Clear();
                var n = ring.DrainTo(batch);
                if (n == 0)
                {
                    Thread.SpinWait(4);
                    continue;
                }

                for (var i = 0; i < n; i++)
                {
                    if (batch[i] != expectedNext)
                    {
                        outOfOrder = true;
                        return;
                    }

                    expectedNext++;
                    receivedCount++;
                }
            }
        });

        producer.Start();
        consumer.Start();
        startGate.Set();

        Assert.True(producer.Join(TimeSpan.FromSeconds(15)), "Producer timed out.");
        Assert.True(consumer.Join(TimeSpan.FromSeconds(15)), "Consumer timed out.");
        Assert.False(outOfOrder, $"Order mismatch near item {expectedNext}");
        Assert.Equal(totalItems, receivedCount);
        Assert.Equal(0, ring.OverflowCount);
    }
}
