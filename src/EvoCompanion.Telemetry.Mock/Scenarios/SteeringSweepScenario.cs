using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Scenarios;

public sealed class SteeringSweepScenario : IScenario
{
    private bool _triggeredRight;
    private bool _triggeredLeft;

    public string Name => "steering_sweep";

    public ScenarioInput Evaluate(double timeSeconds, in TelemetryFrame lastFrame)
    {
        MockGameCommand? cmd = null;
        float steer = 0f;

        if (timeSeconds >= 1.0 && !_triggeredRight)
        {
            _triggeredRight = true;
            cmd = new MockGameCommand(MockGameCommandKind.IndicatorRightToggle);
        }
        else if (timeSeconds >= 10.0 && !_triggeredLeft)
        {
            _triggeredLeft = true;
            cmd = new MockGameCommand(MockGameCommandKind.IndicatorLeftToggle);
        }

        // Right turn 2..6s: 0 -> +90 -> 0
        if (timeSeconds >= 2.0 && timeSeconds < 4.0)
        {
            steer = (float)((timeSeconds - 2.0) / 2.0) * 90f;
        }
        else if (timeSeconds >= 4.0 && timeSeconds < 6.0)
        {
            steer = (1f - (float)((timeSeconds - 4.0) / 2.0)) * 90f;
        }
        // Left turn 11..15s: 0 -> -90 -> 0
        else if (timeSeconds >= 11.0 && timeSeconds < 13.0)
        {
            steer = -(float)((timeSeconds - 11.0) / 2.0) * 90f;
        }
        else if (timeSeconds >= 13.0 && timeSeconds < 15.0)
        {
            steer = -(1f - (float)((timeSeconds - 13.0) / 2.0)) * 90f;
        }

        var throttle = lastFrame.SpeedKmh < 55f ? 0.35f : 0.15f;
        return new ScenarioInput(Throttle: throttle, SteerDegrees: steer, Command: cmd);
    }
}
