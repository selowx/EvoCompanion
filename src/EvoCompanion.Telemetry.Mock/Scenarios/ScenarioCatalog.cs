namespace EvoCompanion.Telemetry.Mock.Scenarios;

public static class ScenarioCatalog
{
    public static IReadOnlyList<string> Names { get; } =
        ["cruise", "kickdown", "lap", "steering_sweep", "ffb_spike", "wheelspin"];

    public static IScenario Create(string name)
    {
        return (name ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "cruise" => new CruiseScenario(),
            "kickdown" => new KickdownScenario(),
            "lap" => new LapScenario(),
            "steering_sweep" or "steeringsweep" => new SteeringSweepScenario(),
            "ffb_spike" or "ffbspike" => new FfbSpikeScenario(),
            "wheelspin" => new WheelspinScenario(),
            _ => new LapScenario()
        };
    }
}
