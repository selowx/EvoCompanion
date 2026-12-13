namespace EvoCompanion.Core.Util;

public sealed class Debouncer
{
    private readonly double _stableSeconds;
    private bool _state;
    private bool _hasPending;
    private double _pendingSince;

    public Debouncer(double stableSeconds, bool initialState = false)
    {
        if (stableSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stableSeconds));
        }

        _stableSeconds = stableSeconds;
        _state = initialState;
    }

    public bool State => _state;

    public bool Update(bool raw, double now)
    {
        if (raw == _state)
        {
            _hasPending = false;
            return _state;
        }

        if (!_hasPending)
        {
            _hasPending = true;
            _pendingSince = now;
        }

        if (now - _pendingSince >= _stableSeconds)
        {
            _state = raw;
            _hasPending = false;
        }

        return _state;
    }

    public void Reset(bool state = false)
    {
        _state = state;
        _hasPending = false;
        _pendingSince = 0.0;
    }
}
