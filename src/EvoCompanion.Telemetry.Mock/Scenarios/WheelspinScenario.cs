using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Scenarios;

public sealed class WheelspinScenario : IScenario
{
    public string Name => "wheelspin";

    public ScenarioInput Evaluate(double timeSeconds, in TelemetryFrame lastFrame)
    {
        var throttle = lastFrame.SpeedKmh < 70f ? 0.55f : 0.85f;
        var spinBonus = (timeSeconds >= 6.0 && timeSeconds <= 8.0) ? 2200f : 0f;

        return new ScenarioInput(
            Throttle: throttle,
            WheelspinRpmBonus: spinBonus);
    }
}
