namespace EvoCompanion.Core.Util;

public sealed class RateLimiter
{
    private readonly double _minInterval;
    private bool _hasAcquired;
    private double _lastAcquire;

    public RateLimiter(double minIntervalSeconds)
    {
        if (minIntervalSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minIntervalSeconds));
        }

        _minInterval = minIntervalSeconds;
    }

    public bool TryAcquire(double now)
    {
        if (!_hasAcquired || now - _lastAcquire >= _minInterval)
        {
            _hasAcquired = true;
            _lastAcquire = now;
            return true;
        }

        return false;
    }

    public void Reset()
    {
        _hasAcquired = false;
        _lastAcquire = 0.0;
    }
}
