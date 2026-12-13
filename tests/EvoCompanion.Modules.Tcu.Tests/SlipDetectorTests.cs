using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class SlipDetectorTests
{
    [Fact]
    public void Slip_RpmFlare25Percent_ActivatesSlipUsesREffAndReleasesAfter03sHysteresis()
    {
        var learner = new GearRatioLearner();
        learner.LoadPersisted(new Dictionary<int, float> { [2] = 68.97f, [3] = 50.16f });
        var settings = new TcuSettings { Mode = TcuMode.Sport };
        var profile = settings.GetProfile(TcuMode.Sport);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var conditioner = new SignalConditioner();
        var slip = new SlipDetector();
        var planner = new ShiftPlanner();

        const double dt = 0.01;
        // Speed 70 km/h in 2nd: expected RPM = 4828 (r_eff = 0.644), flare +25% -> 6035 rpm (r = 0.805)
        for (var i = 0; i < 30; i++)
        {
            var t = i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 2, SpeedKmh = 70f, Rpm = 6035f, MaxRpm = 7500f, Throttle = 0.50f };
            var sig = conditioner.Update(in f, t, dt);
            var active = slip.Update(in f, in sig, learner, settings, dt);
            Assert.True(active);

            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = dt, Frame = f, Signals = sig, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = TcuHoldFlags.Slip, SlipActive = active,
                LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
            });
            Assert.NotEqual(ShiftDecisionKind.Up, dec.Kind);
            Assert.InRange(planner.LastREff, 0.63f, 0.66f);
        }

        // Return to normal RPM (4828): stays active for 0.25 s, releases by 0.31 s
        for (var i = 0; i < 25; i++)
        {
            var t = 0.30 + i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 2, SpeedKmh = 70f, Rpm = 4828f, MaxRpm = 7500f, Throttle = 0.50f };
            var sig = conditioner.Update(in f, t, dt);
            Assert.True(slip.Update(in f, in sig, learner, settings, dt));
        }

        var stillActive = true;
        for (var i = 0; i < 10; i++)
        {
            var t = 0.55 + i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 2, SpeedKmh = 70f, Rpm = 4828f, MaxRpm = 7500f, Throttle = 0.50f };
            var sig = conditioner.Update(in f, t, dt);
            stillActive = slip.Update(in f, in sig, learner, settings, dt);
        }

        Assert.False(stillActive);
    }

    [Fact]
    public void DriftMode_SlipAndHighLatG_HoldsGearAndDisablesLimiterGuard()
    {
        var learner = new GearRatioLearner();
        learner.LoadPersisted(new Dictionary<int, float> { [2] = 68.97f, [3] = 50.16f });
        var settings = new TcuSettings { Mode = TcuMode.Sport, DriftMode = true };
        var profile = settings.GetProfile(TcuMode.Sport);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var conditioner = new SignalConditioner();
        var slip = new SlipDetector();
        var planner = new ShiftPlanner();

        const double dt = 0.01;
        for (var i = 0; i < 30; i++)
        {
            var t = i * dt;
            var f = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                SpeedKmh = 80f,
                Rpm = 7450f, // bouncing off limiter!
                MaxRpm = 7500f,
                Throttle = 1.0f,
                LatG = 0.75f,
                WheelSlip = new WheelQuad<float>(0.02f, 0.02f, 0.40f, 0.40f)
            };
            var sig = conditioner.Update(in f, t, dt);
            var active = slip.Update(in f, in sig, learner, settings, dt);
            Assert.True(active);
            Assert.True(slip.IsDriftHold);

            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = dt, Frame = f, Signals = sig, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = TcuHoldFlags.Slip | TcuHoldFlags.Drift,
                SlipActive = active, DriftHold = slip.IsDriftHold, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
            });
            Assert.Equal(ShiftDecisionKind.None, dec.Kind);
        }
    }
}
