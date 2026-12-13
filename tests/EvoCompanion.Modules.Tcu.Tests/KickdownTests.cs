using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class KickdownTests
{
    private static GearRatioLearner CreateLearner()
    {
        var l = new GearRatioLearner();
        l.LoadPersisted(new Dictionary<int, float>
        {
            [1] = 112.86f, [2] = 68.97f, [3] = 50.16f, [4] = 39.19f, [5] = 31.35f, [6] = 25.71f
        });
        l.SetSessionMaxGear(6);
        return l;
    }

    [Theory]
    [InlineData(TcuMode.Comfort, 5, 85f, 2)] // 5->3: 85*50.16/7500=0.568 <= 0.80, maxSkip=2 -> 2
    [InlineData(TcuMode.Sport, 5, 110f, 2)]  // 5->3: 110*50.16/7500=0.736 <= 0.88, maxSkip=2 -> 2
    [InlineData(TcuMode.Track, 6, 95f, 3)]   // 6->3: 95*50.16/7500=0.635 <= 0.92, maxSkip=3 -> 3
    [InlineData(TcuMode.Comfort, 3, 125f, 0)] // 3->2: 125*68.97/7500=1.15 > 0.80 -> money-shift blocked!
    public void Evaluate_ModeSpecificMaxSkipAndMoneyShiftProtection(TcuMode mode, int gear, float speedKmh, int expectedSteps)
    {
        var settings = new TcuSettings { Mode = mode };
        var profile = settings.GetProfile(mode);
        var learner = CreateLearner();
        var conditioner = new SignalConditioner();
        var kickdown = new KickdownDetector();
        learner.TryGetValidRatio(gear, out var k);

        // Warm up at light throttle 0.20
        for (var i = 0; i < 20; i++)
        {
            var t = i * 0.01;
            var f = new TelemetryFrame { Timestamp = t, Gear = gear, SpeedKmh = speedKmh, Rpm = speedKmh * k, MaxRpm = 7500f, Throttle = 0.20f };
            conditioner.Update(in f, t, 0.01);
        }

        // Sudden floor stab to 1.0
        var stab = new TelemetryFrame { Timestamp = 0.22, Gear = gear, SpeedKmh = speedKmh, Rpm = speedKmh * k, MaxRpm = 7500f, Throttle = 1.0f };
        var sig = conditioner.Update(in stab, 0.22, 0.02);

        var steps = kickdown.Evaluate(in stab, in sig, profile, settings, learner, 0.22, -10.0);
        Assert.Equal(expectedSteps, steps);
    }

    [Fact]
    public void Evaluate_RearmsOnlyAfterThrottleDropsBelow06()
    {
        var settings = new TcuSettings { Mode = TcuMode.Sport };
        var profile = settings.GetProfile(TcuMode.Sport);
        var learner = CreateLearner();
        var kickdown = new KickdownDetector();

        var sigStab = new ConditionedSignals(Load: 0.4f, Load010Ago: 0.2f, ThrottleDot: 5f, Throttle010Ago: 0.2f, RpmDot: 0f, Cornering: false, Braking: false, SteerAbsDeg: 0f);
        var fFull = new TelemetryFrame { Gear = 5, SpeedKmh = 90f, Rpm = 2800f, MaxRpm = 7500f, Throttle = 1.0f };

        // First trigger fires
        Assert.True(kickdown.Evaluate(in fFull, in sigStab, profile, settings, learner, 1.0, -10.0) > 0);
        Assert.False(kickdown.IsArmed);

        // Staying at 0.70 does NOT re-arm
        var f70 = fFull with { Throttle = 0.70f };
        Assert.Equal(0, kickdown.Evaluate(in f70, in sigStab, profile, settings, learner, 1.5, -10.0));
        Assert.False(kickdown.IsArmed);

        // Dropping to 0.50 re-arms
        var f50 = fFull with { Throttle = 0.50f };
        Assert.Equal(0, kickdown.Evaluate(in f50, in sigStab, profile, settings, learner, 1.6, -10.0));
        Assert.True(kickdown.IsArmed);

        // Subsequent stab triggers again
        Assert.True(kickdown.Evaluate(in fFull, in sigStab, profile, settings, learner, 2.0, -10.0) > 0);
    }
}
