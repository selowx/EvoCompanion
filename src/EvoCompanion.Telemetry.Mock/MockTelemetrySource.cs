using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Timing;
using EvoCompanion.Telemetry.Mock.Scenarios;

namespace EvoCompanion.Telemetry.Mock;

public sealed class MockTelemetrySource : ITelemetrySource
{
    public const double DefaultPhysicsHz = 333.0;

    private readonly IScenario _scenario;
    private readonly double _physicsHz;
    private readonly IClock? _clock;
    private TelemetryFrame _lastFrame = TelemetryFrame.Empty;
    private double _elapsed;
    private bool _sessionPublished;

    public MockTelemetrySource(
        IScenario scenario,
        int seed = 42,
        double physicsHz = DefaultPhysicsHz,
        IClock? clock = null)
    {
        _scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));
        _physicsHz = physicsHz > 0 ? physicsHz : DefaultPhysicsHz;
        _clock = clock;
        Drivetrain = new MockDrivetrain(seed);
    }

    public string Name => $"Mock ({_scenario.Name})";
    public TelemetrySourceState State { get; private set; } = TelemetrySourceState.Waiting;
    public MockDrivetrain Drivetrain { get; }
    public event Action<SessionInfo>? SessionChanged;

    public TelemetryFrame Step(double dt, TelemetryHub hub)
    {
        if (!_sessionPublished)
        {
            _sessionPublished = true;
            State = TelemetrySourceState.Connected;
            hub.PublishSession(MockDrivetrain.DefaultSession);
            SessionChanged?.Invoke(MockDrivetrain.DefaultSession);
        }

        _elapsed += dt;
        var input = _scenario.Evaluate(_elapsed, in _lastFrame);
        var frame = Drivetrain.Step(dt, in input, out var highRate);
        if (_clock is not null)
        {
            var now = _clock.Now;
            frame = frame with { Timestamp = now };
            highRate = highRate with { Timestamp = now };
        }

        _lastFrame = frame;
        hub.PushHighRate(in highRate);
        hub.Publish(frame);
        return frame;
    }

    public async Task StartAsync(TelemetryHub hub, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(hub);
        var dt = 1.0 / _physicsHz;
        var delayMs = Math.Max(1, (int)Math.Round(dt * 1000.0));

        try
        {
            while (!ct.IsCancellationRequested)
            {
                Step(dt, hub);
                await Task.Delay(delayMs, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    public ValueTask DisposeAsync()
    {
        State = TelemetrySourceState.Waiting;
        return ValueTask.CompletedTask;
    }
}
