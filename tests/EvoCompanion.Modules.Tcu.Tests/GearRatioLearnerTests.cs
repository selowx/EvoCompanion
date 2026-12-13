using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class GearRatioLearnerTests
{
    [Fact]
    public void Update_Steady12SecondsAfterSettle_BecomesValidWithinOnePercent()
    {
        var learner = new GearRatioLearner();
        const float trueK = 60.0f; // 60 rpm per km/h -> 6000 rpm at 100 km/h
        const double dt = 0.01;

        for (var i = 0; i < 200; i++) // 2.0 s total (first 0.5 s post-gear-change settle + 1.5 s learning)
        {
            var t = i * dt;
            var speed = 60f + i * 0.1f;
            var frame = new TelemetryFrame
            {
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 3,
                SpeedKmh = speed,
                Rpm = speed * trueK,
                MaxRpm = 7500f,
                Clutch = 0f
            };

            learner.Update(in frame, rpmDot: 200f, slipActive: false, t, dt);
        }

        Assert.True(learner.TryGetValidRatio(3, out var learnedK));
        Assert.InRange(Math.Abs(learnedK - trueK) / trueK, 0f, 0.01f);
    }

    [Fact]
    public void Update_HighVarianceCvAbove3Percent_RemainsInvalid()
    {
        var learner = new GearRatioLearner();
        const double dt = 0.01;

        for (var i = 0; i < 250; i++)
        {
            var t = i * dt;
            var k = (i % 2 == 0) ? 50f : 70f; // huge CV ~16%
            var frame = new TelemetryFrame
            {
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                SpeedKmh = 60f,
                Rpm = 60f * k,
                MaxRpm = 7500f,
                Clutch = 0f
            };

            learner.Update(in frame, rpmDot: 100f, slipActive: false, t, dt);
        }

        Assert.False(learner.TryGetValidRatio(2, out _));
    }

    [Fact]
    public void Update_ClutchPressedOrJustShifted_DoesNotLearn()
    {
        var learner = new GearRatioLearner();
        const double dt = 0.01;

        // First 1.5 s with clutch depressed
        for (var i = 0; i < 150; i++)
        {
            var frame = new TelemetryFrame
            {
                Gear = 2,
                SpeedKmh = 50f,
                Rpm = 3500f,
                MaxRpm = 7500f,
                Clutch = 0.5f
            };
            learner.Update(in frame, rpmDot: 0f, slipActive: false, i * dt, dt);
        }

        Assert.False(learner.TryGetValidRatio(2, out _));

        // Gear change every 0.3 s -> never past 0.5 s settle window
        for (var i = 0; i < 200; i++)
        {
            var gear = ((i / 30) % 2) + 2;
            var frame = new TelemetryFrame
            {
                Gear = gear,
                SpeedKmh = 60f,
                Rpm = 3600f,
                MaxRpm = 7500f,
                Clutch = 0f
            };
            learner.Update(in frame, rpmDot: 0f, slipActive: false, 2.0 + i * dt, dt);
        }

        Assert.False(learner.TryGetValidRatio(2, out _));
        Assert.False(learner.TryGetValidRatio(3, out _));
    }
}
