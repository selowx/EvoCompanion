namespace EvoCompanion.Core.Timing;

public sealed class ManualClock : IClock
{
    private double _now;

    public ManualClock(double initialSeconds = 0.0)
    {
        _now = initialSeconds;
    }

    public double Now => _now;

    public void Advance(double seconds)
    {
        if (seconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), "Clock cannot move backward.");
        }

        _now += seconds;
    }

    public void Set(double seconds)
    {
        if (seconds < _now)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), "Clock cannot move backward.");
        }

        _now = seconds;
    }
}
