namespace EvoCompanion.Core.Bus;

/// <summary>
/// Lock-free single-producer/single-consumer ring buffer with overwrite-oldest semantics.
/// </summary>
public sealed class SpscRing<T>
{
    private readonly T[] _buffer;
    private readonly long[] _slotSeq;
    private readonly int _capacity;
    private readonly int _mask;

    private long _head;
    private long _tail;
    private long _overflowCount;

    public SpscRing(int capacity)
    {
        if (capacity <= 0 || (capacity & (capacity - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be a positive power of two.");
        }

        _capacity = capacity;
        _mask = capacity - 1;
        _buffer = new T[capacity];
        _slotSeq = new long[capacity];
        Array.Fill(_slotSeq, -1L);
    }

    public int Capacity => _capacity;

    public long OverflowCount => Volatile.Read(ref _overflowCount);

    public int Count
    {
        get
        {
            var diff = Volatile.Read(ref _tail) - Volatile.Read(ref _head);
            if (diff <= 0)
            {
                return 0;
            }

            return diff > _capacity ? _capacity : (int)diff;
        }
    }

    /// <summary>
    /// Writes an item into the ring. Returns true if written without overwriting an unread item,
    /// or false if the ring was full and the oldest unread item was overwritten.
    /// </summary>
    public bool TryWrite(in T item)
    {
        var tail = Volatile.Read(ref _tail);
        var head = Volatile.Read(ref _head);
        var noOverflow = true;

        if (tail - head >= _capacity)
        {
            noOverflow = false;
            Interlocked.Increment(ref _overflowCount);
            Interlocked.CompareExchange(ref _head, head + 1, head);
        }

        var idx = (int)(tail & _mask);
        Volatile.Write(ref _slotSeq[idx], (tail << 1) | 1L);
        Thread.MemoryBarrier();
        _buffer[idx] = item;
        Volatile.Write(ref _slotSeq[idx], (tail + 1L) << 1);
        Volatile.Write(ref _tail, tail + 1L);

        return noOverflow;
    }

    public int DrainTo(List<T> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var drained = 0;

        while (true)
        {
            var head = Volatile.Read(ref _head);
            var tail = Volatile.Read(ref _tail);
            if (head >= tail)
            {
                break;
            }

            if (tail - head > _capacity)
            {
                Interlocked.CompareExchange(ref _head, tail - _capacity, head);
                continue;
            }

            var idx = (int)(head & _mask);
            var s1 = Volatile.Read(ref _slotSeq[idx]);
            if ((s1 & 1L) != 0 || (s1 >> 1) != head + 1L)
            {
                Interlocked.CompareExchange(ref _head, head + 1L, head);
                continue;
            }

            var val = _buffer[idx];
            Thread.MemoryBarrier();
            var s2 = Volatile.Read(ref _slotSeq[idx]);
            if (s1 != s2)
            {
                Interlocked.CompareExchange(ref _head, head + 1L, head);
                continue;
            }

            if (Interlocked.CompareExchange(ref _head, head + 1L, head) == head)
            {
                destination.Add(val);
                drained++;
            }
        }

        return drained;
    }
}
