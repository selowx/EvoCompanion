using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class HoldsTests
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

    [Fact]
    public void LiftOffHold_FastLiftAtHighRpm_BlocksUpshiftForLiftHold_AndEarlyReleasesOnReapply()
    {
        var settings = new TcuSettings { Mode = TcuMode.Comfort }; // liftHold = 1.0 s
        var profile = settings.GetProfile(TcuMode.Comfort);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateLearner();
        var conditioner = new SignalConditioner();
        var holds = new DrivingHolds();
        var planner = new ShiftPlanner();

        const double dt = 0.01;
        // 0..0.30 s: steady throttle 0.80 in 3rd at speed 80 km/h (r = 0.535, well above U(0.1) ~ 0.324)
        for (var i = 0; i < 30; i++)
        {
            var t = i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 80f, Rpm = 80f * 50.16f, MaxRpm = 7500f, Throttle = 0.80f };
            var sig = conditioner.Update(in f, t, dt);
            holds.Update(in f, in sig, profile, false, false, t, dt);
        }

        // 0.30..0.40 s: fast lift 0.80 -> 0.10 in 0.10 s (Tdot = -7.0 /s <= -3.0)
        for (var i = 0; i < 10; i++)
        {
            var t = 0.30 + i * dt;
            var thr = 0.80f - 0.70f * (i + 1) / 10f;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 80f, Rpm = 80f * 50.16f, MaxRpm = 7500f, Throttle = thr };
            var sig = conditioner.Update(in f, t, dt);
            holds.Update(in f, in sig, profile, false, false, t, dt);
        }

        // 0.40..1.20 s (0.80 s < liftHold 1.0 s): still held at throttle 0.10 -> NO upshift!
        for (var i = 0; i < 80; i++)
        {
            var t = 0.40 + i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 80f, Rpm = 80f * 50.16f, MaxRpm = 7500f, Throttle = 0.10f };
            var sig = conditioner.Update(in f, t, dt);
            var h = holds.Update(in f, in sig, profile, false, false, t, dt);
            Assert.True(h.HasFlag(TcuHoldFlags.LiftOff));

            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = dt, Frame = f, Signals = sig, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = h, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
            });
            Assert.NotEqual(ShiftDecisionKind.Up, dec.Kind);
        }

        // Now test early release: reapply throttle 0.40 (> 0.30) while not cornering for 0.32 s
        var holds2 = new DrivingHolds();
        var cond2 = new SignalConditioner();
        for (var i = 0; i < 30; i++)
        {
            var t = i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 80f, Rpm = 4000f, MaxRpm = 7500f, Throttle = 0.80f };
            var s = cond2.Update(in f, t, dt);
            holds2.Update(in f, in s, TcuModeProfile.CreateTrack(), false, false, t, dt); // liftHold = 3.0 s
        }

        for (var i = 0; i < 10; i++)
        {
            var t = 0.30 + i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 80f, Rpm = 4000f, MaxRpm = 7500f, Throttle = 0.10f };
            var s = cond2.Update(in f, t, dt);
            holds2.Update(in f, in s, TcuModeProfile.CreateTrack(), false, false, t, dt);
        }

        TcuHoldFlags flagsAfterReapply = TcuHoldFlags.LiftOff;
        for (var i = 0; i < 35; i++)
        {
            var t = 0.40 + i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 80f, Rpm = 4000f, MaxRpm = 7500f, Throttle = 0.40f };
            var s = cond2.Update(in f, t, dt);
            flagsAfterReapply = holds2.Update(in f, in s, TcuModeProfile.CreateTrack(), false, false, t, dt);
        }

        Assert.False(flagsAfterReapply.HasFlag(TcuHoldFlags.LiftOff));
    }

    [Fact]
    public void CorneringHold_BlocksUpshiftUntil06sAfterRelease_ButLimiterStillWorks()
    {
        var settings = new TcuSettings { Mode = TcuMode.Comfort };
        var profile = settings.GetProfile(TcuMode.Comfort);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateLearner();
        var conditioner = new SignalConditioner();
        var holds = new DrivingHolds();
        var planner = new ShiftPlanner();

        const double dt = 0.01;
        // 0..1.0 s: mid-corner |LatG|=0.5, light throttle 0.20, r = 0.53 (above U(0.2)=0.348)
        for (var i = 0; i < 100; i++)
        {
            var t = i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 80f, Rpm = 80f * 50.16f, MaxRpm = 7500f, Throttle = 0.20f, LatG = 0.50f };
            var sig = conditioner.Update(in f, t, dt);
            var h = holds.Update(in f, in sig, profile, false, false, t, dt);
            Assert.True(h.HasFlag(TcuHoldFlags.Cornering));

            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = dt, Frame = f, Signals = sig, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = h, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
            });
            Assert.NotEqual(ShiftDecisionKind.Up, dec.Kind);
        }

        // 1.0..1.55 s: straight (LatG=0), still within 0.6 s post-release hold -> no upshift
        for (var i = 0; i < 55; i++)
        {
            var t = 1.0 + i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 80f, Rpm = 80f * 50.16f, MaxRpm = 7500f, Throttle = 0.20f, LatG = 0.0f };
            var sig = conditioner.Update(in f, t, dt);
            var h = holds.Update(in f, in sig, profile, false, false, t, dt);
            Assert.True(h.HasFlag(TcuHoldFlags.Cornering));
        }

        // 1.60..2.00 s: post-release expired -> upshift allowed
        var upshifted = false;
        for (var i = 0; i < 40; i++)
        {
            var t = 1.60 + i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 80f, Rpm = 80f * 50.16f, MaxRpm = 7500f, Throttle = 0.20f, LatG = 0.0f };
            var sig = conditioner.Update(in f, t, dt);
            var h = holds.Update(in f, in sig, profile, false, false, t, dt);
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = dt, Frame = f, Signals = sig, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = h, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
            });
            if (dec.Kind == ShiftDecisionKind.Up)
            {
                upshifted = true;
                break;
            }
        }

        Assert.True(upshifted);

        // Limiter guard still works in a corner!
        var limPlanner = new ShiftPlanner();
        var limFired = false;
        for (var i = 0; i < 25; i++)
        {
            var t = 3.0 + i * dt;
            var f = new TelemetryFrame { Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 3, SpeedKmh = 148f, Rpm = 7450f, MaxRpm = 7500f, Throttle = 1.0f, LatG = 0.8f };
            var sig = conditioner.Update(in f, t, dt);
            var dec = limPlanner.Evaluate(new PlannerInput
            {
                Time = t, Dt = dt, Frame = f, Signals = sig, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = TcuHoldFlags.Cornering, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
            });
            if (dec.Reason == ShiftDecisionReason.LimiterGuard)
            {
                limFired = true;
                break;
            }
        }

        Assert.True(limFired);
    }

    [Fact]
    public void CorneringHold_SpeedAndLockScaled_DoesNotTriggerOnGentleLowSpeedBend()
    {
        var conditioner = new SignalConditioner();

        // 900 deg road car: 25 deg steering = 25/450 = 0.0556 normalized at 35 km/h with low LatG (0.12 g)
        var gentleBend = new TelemetryFrame
        {
            Timestamp = 0.10,
            Status = GameStatus.Live,
            IsFresh = true,
            SpeedKmh = 35f,
            SteerDegrees = 25f,
            SteerNormalized = 25f / 450f,
            LatG = 0.12f
        };

        var sigGentle = conditioner.Update(in gentleBend, 0.10, 0.01);
        Assert.False(sigGentle.Cornering);

        // High-speed turn-in (80 km/h, 10% lock = 0.10 normalized) triggers predictive cornering hold
        var highSpeedTurn = gentleBend with
        {
            Timestamp = 0.11,
            SpeedKmh = 80f,
            SteerNormalized = 0.10f,
            SteerDegrees = 45f,
            LatG = 0.20f
        };

        var sigFast = conditioner.Update(in highSpeedTurn, 0.11, 0.01);
        Assert.True(sigFast.Cornering);
    }
}
