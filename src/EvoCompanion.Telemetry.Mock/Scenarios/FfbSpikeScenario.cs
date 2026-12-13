using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Telemetry.Mock.Scenarios;

public sealed class FfbSpikeScenario : IScenario
{
    public string Name => "ffb_spike";

    public ScenarioInput Evaluate(double timeSeconds, in TelemetryFrame lastFrame)
    {
        // Steady high-speed driving with normal cornering load, plus scripted impacts and isolated kerb spikes
        var throttle = lastFrame.SpeedKmh < 120f ? 0.65f : 0.30f;
        var baseCurve = 0.008f * MathF.Sin((float)(timeSeconds * 0.6));

        var ffbSpike = 0f;
        var latGBonus = 0f;
        var vertGBonus = 0f;

        // Impact event every 15 seconds (e.g. t=15.0, 30.0, 45.0) lasting 50 ms
        var phase15 = timeSeconds % 15.0;
        if (timeSeconds >= 10.0 && phase15 < 0.05)
        {
            latGBonus = 4.2f;
            vertGBonus = 3.1f;
            ffbSpike = 1.0f;
        }
        // Isolated kerb spike every 4 seconds lasting 6 ms (~1-2 physics ticks)
        else if (timeSeconds >= 3.0 && (timeSeconds % 4.0) < 0.006)
        {
            ffbSpike = 0.95f;
        }

        return new ScenarioInput(
            Throttle: throttle,
            Curvature: baseCurve,
            FfbSpike: ffbSpike,
            LatGBonus: latGBonus,
            VertGBonus: vertGBonus);
    }
}
