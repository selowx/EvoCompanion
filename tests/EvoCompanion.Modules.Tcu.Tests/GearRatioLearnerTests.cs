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

    [Fact]
    public void UpdateAndLoadPersisted_RejectsPoisonedLowFirstGearRatioAndIdleCoasting()
    {
        var learner = new GearRatioLearner();

        // Persisted bogus 1st-gear ratio (e.g. 16.79 rpm/kmh from idle auto-clutch roll) must be rejected
        var rejected = learner.LoadPersisted(new Dictionary<int, float> { [1] = 16.787783f, [3] = 50.16f }, maxRpm: 7000f);
        Assert.True(rejected);
        Assert.False(learner.TryGetValidRatio(1, out _));
        Assert.True(learner.TryGetValidRatio(3, out _));

        // Idle coasting / braking in 1st gear at 55 km/h & 950 RPM must never be learned
        const double dt = 0.01;
        for (var i = 0; i < 200; i++)
        {
            var f = new TelemetryFrame
            {
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 1,
                SpeedKmh = 55f,
                Rpm = 950f,
                MaxRpm = 7000f,
                Clutch = 0f,
                Brake = 0f
            };
            learner.Update(in f, rpmDot: 0f, slipActive: false, i * dt, dt);
        }

        Assert.False(learner.TryGetValidRatio(1, out _));

        // Self-healing deadlock breaker: if a wrong persisted gear-2 ratio causes persistent false slip
        // with zero physical wheel slip, SlipDetector flags SuspectedBadRatioGear within 1.5 s
        var staleLearner = new GearRatioLearner();
        staleLearner.LoadPersisted(new Dictionary<int, float> { [2] = 35f }, maxRpm: 7000f);
        var slip = new SlipDetector();
        var settings = new TcuSettings();
        var sig = new ConditionedSignals(0.3f, 0.3f, 0f, 0.3f, RpmDot: 100f, false, false, 0f);
        int? flagged = null;

        for (var i = 0; i < 160; i++)
        {
            var f = new TelemetryFrame
            {
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                SpeedKmh = 45f,
                Rpm = 45f * 70f, // true K=70 vs stale K=35 (+100% mismatch, zero wheel slip)
                MaxRpm = 7000f,
                Throttle = 0.3f
            };
            slip.Update(in f, in sig, staleLearner, settings, 0.01);
            if (slip.SuspectedBadRatioGear.HasValue)
            {
                flagged = slip.SuspectedBadRatioGear;
                break;
            }
        }

        Assert.Equal(2, flagged);
    }
}
