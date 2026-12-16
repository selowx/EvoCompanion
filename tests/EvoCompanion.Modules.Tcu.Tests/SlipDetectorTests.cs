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

    [Fact]
    public void Slip_FrontWheelSpinAndTcActive_TriggersSlipForFwdAndAwd()
    {
        var learner = new GearRatioLearner();
        var settings = new TcuSettings { SlipThreshold = 0.15f };
        var conditioner = new SignalConditioner();
        var slip = new SlipDetector();

        // FWD front-left wheelspin (RL/RR = 0)
        var fwdSpin = new TelemetryFrame
        {
            Timestamp = 0.10,
            Status = GameStatus.Live,
            IsFresh = true,
            Gear = 2,
            SpeedKmh = 60f,
            Rpm = 4500f,
            MaxRpm = 7000f,
            Throttle = 0.80f,
            WheelSlip = new WheelQuad<float>(0.35f, 0.02f, 0.0f, 0.0f)
        };
        var sig1 = conditioner.Update(in fwdSpin, 0.10, 0.01);
        Assert.True(slip.Update(in fwdSpin, in sig1, learner, settings, 0.01));

        // Reset and verify native TcActive under throttle also triggers slip
        slip.Reset();
        var tcFrame = fwdSpin with
        {
            Timestamp = 0.20,
            WheelSlip = new WheelQuad<float>(0.02f, 0.02f, 0.02f, 0.02f),
            TcActive = true
        };
        var sig2 = conditioner.Update(in tcFrame, 0.20, 0.01);
        Assert.True(slip.Update(in tcFrame, in sig2, learner, settings, 0.01));
    }

    [Fact]
    public void IsRearLocking_DetectsFrontWheelLockupUnderBraking()
    {
        var settings = new TcuSettings { SlipThreshold = 0.15f };
        var frontLock = new TelemetryFrame
        {
            Brake = 0.60f,
            WheelSlip = new WheelQuad<float>(0.30f, 0.25f, 0.01f, 0.01f)
        };

        Assert.True(SlipDetector.IsRearLocking(in frontLock, settings));
    }

    [Fact]
    public void AutoDrift_CounterSteerAndTransitionLinger_EngagesWithoutManualDriftMode_AndIgnoresGripCornering()
    {
        var learner = new GearRatioLearner();
        var settings = new TcuSettings { AutoDriftDetectionEnabled = true, DriftMode = false };
        var slip = new SlipDetector();
        var sig = default(ConditionedSignals);

        // 1) Hard grip cornering (1.2 g right, steering right, 4 deg body slip) -> must NOT engage drift hold
        for (var i = 0; i < 60; i++)
        {
            var fGrip = new TelemetryFrame
            {
                Timestamp = i * 0.01,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 3,
                SpeedKmh = 110f,
                Rpm = 5500f,
                MaxRpm = 7500f,
                Throttle = 0.85f,
                LatG = +1.2f,
                SteerNormalized = +0.28f, // steering INTO the right turn
                BodySlipDeg = 4.0f
            };
            slip.Update(in fGrip, in sig, learner, settings, 0.01);
            Assert.False(slip.IsDriftHold);
        }

        // 2) Counter-steer drift (right-hand drift: LatG > 0, Steer < 0, BodySlipDeg = 14 deg) -> engages within ~0.20 s
        for (var i = 0; i < 25; i++)
        {
            var fDrift = new TelemetryFrame
            {
                Timestamp = 1.0 + i * 0.01,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                SpeedKmh = 70f,
                Rpm = 6800f,
                MaxRpm = 7500f,
                Throttle = 0.90f,
                LatG = +0.65f,
                SteerNormalized = -0.35f, // counter-steering left!
                BodySlipDeg = 14.0f
            };
            slip.Update(in fDrift, in sig, learner, settings, 0.01);
        }

        Assert.True(slip.IsAutoDriftActive);
        Assert.True(slip.IsDriftHold);

        // 3) Brief 0.40 s transition (passing through 0 deg slip) -> stays held!
        for (var i = 0; i < 40; i++)
        {
            var fTrans = new TelemetryFrame
            {
                Timestamp = 2.0 + i * 0.01,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                SpeedKmh = 68f,
                Rpm = 6500f,
                MaxRpm = 7500f,
                Throttle = 0.70f,
                LatG = 0.0f,
                SteerNormalized = 0.0f,
                BodySlipDeg = 2.0f
            };
            slip.Update(in fTrans, in sig, learner, settings, 0.01);
            Assert.True(slip.IsDriftHold);
        }

        // 4) Straightened out for another 0.45 s (total 0.85 s > 0.75 s linger) -> releases cleanly!
        for (var i = 0; i < 45; i++)
        {
            var fStraight = new TelemetryFrame
            {
                Timestamp = 2.40 + i * 0.01,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                SpeedKmh = 75f,
                Rpm = 6000f,
                MaxRpm = 7500f,
                Throttle = 0.80f,
                LatG = 0.05f,
                SteerNormalized = 0.01f,
                BodySlipDeg = 1.0f
            };
            slip.Update(in fStraight, in sig, learner, settings, 0.01);
        }

        Assert.False(slip.IsAutoDriftActive);
        Assert.False(slip.IsDriftHold);
    }
}
