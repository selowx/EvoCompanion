using EvoCompanion.Telemetry.Mock;
using EvoCompanion.Telemetry.Mock.Scenarios;
using Xunit;

namespace EvoCompanion.Telemetry.Tests.Mock;

public sealed class MockLoopbackTests
{
    [Fact]
    public void LoopbackEmitter_ShiftUpPulse_ChangesGearInDrivetrain()
    {
        var dt = new MockDrivetrain(seed: 7);
        dt.SetInitialState(gear: 1, speedKmh: 45f);
        var loopback = new MockGameLoopbackEmitter(dt.ApplyCommand);
        loopback.BindVJoyButton(1, 1, new MockGameCommand(MockGameCommandKind.ShiftUp));

        loopback.SetVJoyButton(1, 1, true);
        dt.Step(0.04, new ScenarioInput(Throttle: 0.5f), out _);
        Assert.Equal(0, dt.Gear);

        loopback.SetVJoyButton(1, 1, false);
        dt.Step(0.06, new ScenarioInput(Throttle: 0.5f), out _);
        Assert.Equal(2, dt.Gear);
    }
}
