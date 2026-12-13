using EvoCompanion.Core.Bus;
using EvoCompanion.Telemetry.Mock;
using EvoCompanion.Telemetry.Mock.Scenarios;
using Xunit;

namespace EvoCompanion.Telemetry.Tests.Mock;

public sealed class ScenarioTests
{
    [Fact]
    public void FfbSpikeScenario_ProducesScriptedImpactsAndKerbSpikes()
    {
        var src = new MockTelemetrySource(new FfbSpikeScenario(), seed: 11);
        var hub = new TelemetryHub();

        var sawImpact = false;
        var sawSpike = false;

        for (var i = 0; i < 6000; i++) // 18 seconds at ~333 Hz
        {
            var f = src.Step(0.003, hub);
            if (Math.Sqrt(f.LatG * f.LatG + f.LongG * f.LongG) > 3.5 && Math.Abs(f.VertG - 1f) > 2.5f)
            {
                sawImpact = true;
            }

            if (Math.Abs(f.FinalFf) >= 0.9f && Math.Abs(f.LatG) < 2.0f)
            {
                sawSpike = true;
            }
        }

        Assert.True(sawImpact, "Expected FfbSpikeScenario to generate high-G impacts.");
        Assert.True(sawSpike, "Expected FfbSpikeScenario to generate kerb FFB spikes.");
    }

    [Fact]
    public void ScenarioBuilder_HoldAndRamp_ProducesExactTimestamps()
    {
        var frames = new ScenarioBuilder()
            .At(100.0)
            .Hold(0.1, f => f with { Throttle = 0.2f })
            .Ramp(0.1, (f, p) => f with { Throttle = 0.2f + 0.8f * p })
            .Build();

        Assert.Equal(20, frames.Count);
        Assert.Equal(0.01, frames[0].Timestamp, 5);
        Assert.Equal(0.20, frames[^1].Timestamp, 5);
        Assert.Equal(0.2f, frames[9].Throttle, 5);
        Assert.Equal(1.0f, frames[^1].Throttle, 5);
    }
}
