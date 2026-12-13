using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Scenarios;

public sealed class LapScenario : IScenario
{
    public string Name => "lap";

    public ScenarioInput Evaluate(double timeSeconds, in TelemetryFrame lastFrame)
    {
        // Repeating 60-second circuit lap: straights, braking zones, mid-corner lifts, high-G turns
        var t = timeSeconds % 60.0;

        if (t < 15.0)
        {
            // Main straight: hard acceleration
            return new ScenarioInput(Throttle: 0.95f);
        }

        if (t < 20.0)
        {
            // Heavy braking zone into T1
            return new ScenarioInput(Throttle: 0f, Brake: 0.85f);
        }

        if (t < 28.0)
        {
            // Right-hand corner with mid-corner lift then exit power
            var throttle = t < 23.0 ? 0.15f : 0.65f;
            return new ScenarioInput(Throttle: throttle, Curvature: 0.012f, SteerDegrees: 75f);
        }

        if (t < 40.0)
        {
            // Back straight
            return new ScenarioInput(Throttle: 0.90f);
        }

        if (t < 45.0)
        {
            // Braking into hairpin
            return new ScenarioInput(Throttle: 0f, Brake: 0.90f);
        }

        if (t < 53.0)
        {
            // Left-hand corner
            var throttle = t < 48.0 ? 0.20f : 0.70f;
            return new ScenarioInput(Throttle: throttle, Curvature: -0.014f, SteerDegrees: -90f);
        }

        // Exit onto main straight
        return new ScenarioInput(Throttle: 0.85f);
    }
}
