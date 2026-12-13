using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Scenarios;

public sealed class CruiseScenario : IScenario
{
    public string Name => "cruise";

    public ScenarioInput Evaluate(double timeSeconds, in TelemetryFrame lastFrame)
    {
        // Smoothly accelerate up to ~90 km/h under light throttle, then hold cruising speed
        var speed = lastFrame.SpeedKmh;
        float throttle;
        if (speed < 85f)
        {
            throttle = 0.30f;
        }
        else if (speed < 92f)
        {
            throttle = 0.22f;
        }
        else
        {
            throttle = 0.14f;
        }

        return new ScenarioInput(Throttle: throttle);
    }
}
