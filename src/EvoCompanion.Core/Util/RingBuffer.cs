namespace EvoCompanion.Core.Util;

public sealed class RingBuffer<T>
{
    private readonly T[] _buffer;
    private int _writeIndex;
    private int _count;

    public RingBuffer(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
        }

        _buffer = new T[capacity];
    }

    public int Capacity => _buffer.Length;
    public int Count => _count;

    public T this[int indexFromNewest]
    {
        get
        {
            if ((uint)indexFromNewest >= (uint)_count)
            {
                throw new ArgumentOutOfRangeException(nameof(indexFromNewest));
            }

            var idx = _writeIndex - 1 - indexFromNewest;
            if (idx < 0)
            {
                idx += _buffer.Length;
            }

            return _buffer[idx];
        }
    }

    public void Add(T item)
    {
        _buffer[_writeIndex] = item;
        _writeIndex++;
        if (_writeIndex == _buffer.Length)
        {
            _writeIndex = 0;
        }

        if (_count < _buffer.Length)
        {
            _count++;
        }
    }

    public void Clear()
    {
        Array.Clear(_buffer, 0, _buffer.Length);
        _writeIndex = 0;
        _count = 0;
    }
}
