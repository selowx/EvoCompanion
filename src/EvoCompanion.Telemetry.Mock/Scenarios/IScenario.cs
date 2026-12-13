using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Scenarios;

public interface IScenario
{
    string Name { get; }
    ScenarioInput Evaluate(double timeSeconds, in TelemetryFrame lastFrame);
}
