namespace EvoCompanion.Core.Util;

public sealed class TimedSeries
{
    private readonly double _capacitySeconds;
    private readonly double[] _times;
    private readonly float[] _values;
    private int _start;
    private int _count;

    public TimedSeries(double capacitySeconds, int maxSamples)
    {
        if (capacitySeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacitySeconds));
        }

        if (maxSamples <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSamples));
        }

        _capacitySeconds = capacitySeconds;
        _times = new double[maxSamples];
        _values = new float[maxSamples];
    }

    public int Count => _count;

    public void Add(double timestamp, float value)
    {
        var cap = _times.Length;
        if (_count == cap)
        {
            _start = (_start + 1) % cap;
            _count--;
        }

        var writeIdx = (_start + _count) % cap;
        _times[writeIdx] = timestamp;
        _values[writeIdx] = value;
        _count++;

        var cutoff = timestamp - _capacitySeconds;
        while (_count > 2)
        {
            var nextIdx = (_start + 1) % cap;
            if (_times[nextIdx] <= cutoff)
            {
                _start = nextIdx;
                _count--;
            }
            else
            {
                break;
            }
        }
    }

    public bool TryGetValueAt(double timestamp, out float value)
    {
        if (_count == 0)
        {
            value = 0f;
            return false;
        }

        var cap = _times.Length;
        var oldestIdx = _start;
        if (_count == 1 || timestamp <= _times[oldestIdx])
        {
            value = _values[oldestIdx];
            return true;
        }

        var newestIdx = (_start + _count - 1) % cap;
        if (timestamp >= _times[newestIdx])
        {
            value = _values[newestIdx];
            return true;
        }

        // Binary search over logical indices [0, _count - 1]
        var lo = 0;
        var hi = _count - 1;
        while (lo + 1 < hi)
        {
            var mid = (lo + hi) >> 1;
            var midIdx = (_start + mid) % cap;
            if (_times[midIdx] <= timestamp)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        var i0 = (_start + lo) % cap;
        var i1 = (_start + hi) % cap;
        var dt = _times[i1] - _times[i0];
        if (dt <= 0.0)
        {
            value = _values[i1];
            return true;
        }

        var alpha = (float)((timestamp - _times[i0]) / dt);
        value = _values[i0] + alpha * (_values[i1] - _values[i0]);
        return true;
    }

    public float ValueAt(double timestamp)
    {
        if (!TryGetValueAt(timestamp, out var value))
        {
            throw new InvalidOperationException("TimedSeries is empty.");
        }

        return value;
    }

    public void Clear()
    {
        _start = 0;
        _count = 0;
    }
}
