using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Scenarios;

public sealed class KickdownScenario : IScenario
{
    public string Name => "kickdown";

    public ScenarioInput Evaluate(double timeSeconds, in TelemetryFrame lastFrame)
    {
        // 0..10s cruise to ~85 km/h; 10..16s sudden full-throttle stab; then ease back
        if (timeSeconds < 10.0)
        {
            var throttle = lastFrame.SpeedKmh < 85f ? 0.35f : 0.18f;
            return new ScenarioInput(Throttle: throttle);
        }

        if (timeSeconds < 16.0)
        {
            return new ScenarioInput(Throttle: 1.0f);
        }

        return new ScenarioInput(Throttle: 0.25f);
    }
}
