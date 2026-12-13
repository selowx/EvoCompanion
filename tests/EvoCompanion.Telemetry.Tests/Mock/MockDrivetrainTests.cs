using EvoCompanion.Telemetry.Mock;
using EvoCompanion.Telemetry.Mock.Scenarios;
using Xunit;

namespace EvoCompanion.Telemetry.Tests.Mock;

public sealed class MockDrivetrainTests
{
    [Fact]
    public void Step_SteadyGear_RpmMatchesSpeedDerivedRatio()
    {
        var dt = new MockDrivetrain(seed: 123);
        dt.SetInitialState(gear: 3, speedKmh: 80f);

        var frame = dt.Step(0.01, new ScenarioInput(Throttle: 0.2f), out _);
        var expectedRpm = MockDrivetrain.ExpectedRpmForSpeed(3, frame.SpeedKmh);

        Assert.Equal(3, frame.Gear);
        Assert.InRange(Math.Abs(frame.Rpm - expectedRpm), 0f, 5f);
    }

    [Fact]
    public void ApplyCommand_ShiftUp_TransitionsThroughNeutralFor80Ms()
    {
        var dt = new MockDrivetrain(seed: 1);
        dt.SetInitialState(gear: 1, speedKmh: 40f);
        dt.ApplyCommand(new MockGameCommand(MockGameCommandKind.ShiftUp));

        // Immediately in neutral during shift delay
        var f1 = dt.Step(0.04, new ScenarioInput(Throttle: 0.5f), out _);
        Assert.Equal(0, f1.Gear);
        Assert.True(dt.IsShifting);

        // After 80 ms shift completes -> gear 2
        var f2 = dt.Step(0.05, new ScenarioInput(Throttle: 0.5f), out _);
        Assert.Equal(2, f2.Gear);
        Assert.False(dt.IsShifting);
    }

    [Fact]
    public void Step_SameSeed_ProducesIdenticalFrames()
    {
        var d1 = new MockDrivetrain(seed: 99);
        var d2 = new MockDrivetrain(seed: 99);
        var input = new ScenarioInput(Throttle: 0.8f, Curvature: 0.01f);

        for (var i = 0; i < 100; i++)
        {
            var f1 = d1.Step(0.01, in input, out var h1);
            var f2 = d2.Step(0.01, in input, out var h2);
            Assert.Equal(f1, f2);
            Assert.Equal(h1, h2);
        }
    }
}
