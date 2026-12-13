using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock;

public sealed class ScenarioBuilder
{
    private double _hz = 100.0;
    private double _time;
    private long _sequence;
    private TelemetryFrame _current = new()
    {
        Status = GameStatus.Live,
        IsFresh = true,
        Gear = 1,
        Rpm = 2000f,
        MaxRpm = 7500f,
        SpeedKmh = 30f
    };

    private readonly List<TelemetryFrame> _frames = [];

    public ScenarioBuilder At(double hz)
    {
        if (hz <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hz));
        }

        _hz = hz;
        return this;
    }

    public ScenarioBuilder StartWith(TelemetryFrame initial)
    {
        _current = initial ?? throw new ArgumentNullException(nameof(initial));
        _time = initial.Timestamp;
        _sequence = initial.Sequence;
        return this;
    }

    public ScenarioBuilder Hold(double seconds, Func<TelemetryFrame, TelemetryFrame> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        var steps = Math.Max(1, (int)Math.Round(seconds * _hz));
        var dt = 1.0 / _hz;

        for (var i = 0; i < steps; i++)
        {
            _time += dt;
            _sequence++;
            _current = transform(_current) with
            {
                Timestamp = _time,
                Sequence = _sequence
            };
            _frames.Add(_current);
        }

        return this;
    }

    public ScenarioBuilder Ramp(double seconds, Func<TelemetryFrame, float, TelemetryFrame> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        var steps = Math.Max(1, (int)Math.Round(seconds * _hz));
        var dt = 1.0 / _hz;

        for (var i = 0; i < steps; i++)
        {
            _time += dt;
            _sequence++;
            var progress = steps == 1 ? 1f : (float)i / (steps - 1);
            _current = transform(_current, progress) with
            {
                Timestamp = _time,
                Sequence = _sequence
            };
            _frames.Add(_current);
        }

        return this;
    }

    public List<TelemetryFrame> Build() => [.. _frames];
}
