using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class BrakingDownshiftTests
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
    public void HardBraking_From6thAt200Kmh_SequentialDownshiftsAtLeast025sApartAndNeverOverRev()
    {
        var settings = new TcuSettings { Mode = TcuMode.Sport }; // rBrake = 0.72
        var profile = settings.GetProfile(TcuMode.Sport);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateLearner();
        var conditioner = new SignalConditioner();
        var planner = new ShiftPlanner();

        var gear = 6;
        var speed = 200f;
        var lastShift = -10.0;
        var shiftTimes = new List<double>();
        const double dt = 0.01;

        for (var i = 0; i < 500; i++) // 5 s heavy braking (~40 km/h per s decel -> 200 -> 20)
        {
            var t = i * dt;
            speed = Math.Max(20f, speed - 36f * (float)dt);
            learner.TryGetValidRatio(gear, out var k);
            var f = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = gear,
                SpeedKmh = speed,
                Rpm = speed * k,
                MaxRpm = 7500f,
                Throttle = 0f,
                Brake = 0.90f,
                LongG = -1.0f
            };

            var sig = conditioner.Update(in f, t, dt);
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = dt, Frame = f, Signals = sig, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = TcuHoldFlags.Braking,
                LastShiftTime = lastShift, LastUpshiftTime = -10, MaxGear = 6
            });

            if (dec.Kind == ShiftDecisionKind.Down)
            {
                Assert.Equal(ShiftDecisionReason.BrakingDownshift, dec.Reason);
                Assert.True(planner.LastProjDown <= settings.ROverRev,
                    $"Over-rev projected: {planner.LastProjDown:F3}");
                if (shiftTimes.Count > 0)
                {
                    Assert.True(t - shiftTimes[^1] >= settings.CooldownBrake - 1e-6);
                }

                shiftTimes.Add(t);
                gear--;
                lastShift = t;
            }
        }

        Assert.True(gear <= 2, $"Expected braking downshifts down to at least 2nd, ended in {gear}.");
        Assert.True(shiftTimes.Count >= 4);
    }

    [Fact]
    public void BrakingDownshift_AbsActive_DefersUnlessBelowStallGuardD0()
    {
        var settings = new TcuSettings { Mode = TcuMode.Sport }; // D(0)=0.25, rBrake=0.72
        var profile = settings.GetProfile(TcuMode.Sport);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateLearner();
        var conditioner = new SignalConditioner();
        var planner = new ShiftPlanner();

        // In 4th at 95 km/h: r = 95*39.19/7500 = 0.496 (> D(0)=0.25), r_proj(3) = 0.635 (<= 0.72)
        // ABS active -> MUST defer!
        var fAbs = new TelemetryFrame
        {
            Timestamp = 1.0, Status = GameStatus.Live, IsFresh = true, Gear = 4, SpeedKmh = 95f,
            Rpm = 95f * 39.19f, MaxRpm = 7500f, Brake = 0.95f, LongG = -0.9f, AbsActive = true
        };
        var sig1 = conditioner.Update(in fAbs, 1.0, 0.01);
        var dec1 = planner.Evaluate(new PlannerInput
        {
            Time = 1.0, Dt = 0.01, Frame = fAbs, Signals = sig1, Settings = settings, Profile = profile,
            Curves = curves, Learner = learner, Holds = TcuHoldFlags.Braking, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
        });
        Assert.Equal(ShiftDecisionKind.None, dec1.Kind);

        // Now at 40 km/h in 4th: r = 40*39.19/7500 = 0.209 < D(0)=0.25 -> stall guard overrides ABS!
        var fStall = fAbs with { Timestamp = 1.1, SpeedKmh = 40f, Rpm = 40f * 39.19f };
        var sig2 = conditioner.Update(in fStall, 1.1, 0.01);
        var dec2 = planner.Evaluate(new PlannerInput
        {
            Time = 1.1, Dt = 0.01, Frame = fStall, Signals = sig2, Settings = settings, Profile = profile,
            Curves = curves, Learner = learner, Holds = TcuHoldFlags.Braking, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
        });
        Assert.Equal(ShiftDecisionKind.Down, dec2.Kind);
        Assert.Equal(ShiftDecisionReason.BrakingDownshift, dec2.Reason);
    }

    [Fact]
    public void ComfortBraking_LightBrakeHoldsGear_AndFirmBrakingDownshiftsCalmly()
    {
        var settings = new TcuSettings { Mode = TcuMode.Comfort }.Clamp();
        var profile = settings.GetProfile(TcuMode.Comfort);
        var curves = profile.CreateEffectiveCurves();
        var learner = CreateLearner();
        var conditioner = new SignalConditioner();
        var planner = new ShiftPlanner();

        // 1) Light braking (Brake=0.20, LongG=-0.22g) in 5th at r=0.33 (rProjDn=0.41) -> should NOT aggressively downshift
        for (var i = 0; i < 60; i++)
        {
            var t = i * 0.01;
            var fLight = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 5,
                SpeedKmh = 108f,
                Rpm = 108f * 31.35f, // 3386 / 10249 = 0.330, 4th proj = 0.413
                MaxRpm = 10249f,
                Throttle = 0f,
                Brake = 0.20f,
                LongG = -0.22f
            };
            var sig = conditioner.Update(in fLight, t, 0.01);
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = fLight, Signals = sig, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = TcuHoldFlags.Braking,
                LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6, EffectiveMode = TcuMode.Comfort
            });
            Assert.Equal(ShiftDecisionKind.None, dec.Kind);
        }

        // 2) Firm braking in Comfort: stays below EffectiveRBrake (0.42) and spaces shifts >= 0.65 s apart
        var gear = 6;
        var speed = 175f;
        var lastShift = -10.0;
        var shiftTimes = new List<double>();
        const double dt = 0.01;

        for (var i = 0; i < 600; i++)
        {
            var t = 10.0 + i * dt;
            speed = Math.Max(20f, speed - 26f * (float)dt);
            learner.TryGetValidRatio(gear, out var k);
            var fFirm = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = gear,
                SpeedKmh = speed,
                Rpm = speed * k,
                MaxRpm = 10249f,
                Throttle = 0f,
                Brake = 0.70f,
                LongG = -0.75f
            };

            var sig = conditioner.Update(in fFirm, t, dt);
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = dt, Frame = fFirm, Signals = sig, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = TcuHoldFlags.Braking,
                LastShiftTime = lastShift, LastUpshiftTime = -10, MaxGear = 6, EffectiveMode = TcuMode.Comfort
            });

            if (dec.Kind == ShiftDecisionKind.Down && dec.Reason == ShiftDecisionReason.BrakingDownshift)
            {
                Assert.True(planner.LastProjDown <= profile.EffectiveRBrake(settings.ROverRev) + 1e-4f,
                    $"Comfort braking downshift projected too high: {planner.LastProjDown:F3}");
                if (shiftTimes.Count > 0)
                {
                    Assert.True(t - shiftTimes[^1] >= 0.65 - 1e-6,
                        $"Comfort braking downshifts too close together: {t - shiftTimes[^1]:F3}s");
                }

                shiftTimes.Add(t);
                gear--;
                lastShift = t;
            }
        }

        Assert.NotEmpty(shiftTimes);
    }

    [Fact]
    public void SportVsTrackBraking_SportIsControlledOnLightBrake_WhileTrackRemainsAggressive()
    {
        var sportSettings = new TcuSettings { Mode = TcuMode.Sport }.Clamp();
        var sportProfile = sportSettings.GetProfile(TcuMode.Sport);
        var sportCurves = sportProfile.CreateEffectiveCurves();

        var trackSettings = new TcuSettings { Mode = TcuMode.Track }.Clamp();
        var trackProfile = trackSettings.GetProfile(TcuMode.Track);
        var trackCurves = trackProfile.CreateEffectiveCurves();

        var learner = CreateLearner();
        var sportCond = new SignalConditioner();
        var trackCond = new SignalConditioner();
        var sportPlanner = new ShiftPlanner();
        var trackPlanner = new ShiftPlanner();

        // Moderate/light street braking (Brake=0.25, LongG=-0.22g) in 4th at 95 km/h:
        // r = 95*39.19/7500 = 0.496, rProj(3) = 95*50.16/7500 = 0.635
        // Sport must NOT bang a 63.5% RPM downshift; Track SHOULD downshift aggressively!
        var sportDownshifted = false;
        var trackDownshifted = false;

        for (var i = 0; i < 40; i++)
        {
            var t = i * 0.01;
            var f = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 4,
                SpeedKmh = 95f,
                Rpm = 95f * 39.19f,
                MaxRpm = 7500f,
                Throttle = 0f,
                Brake = 0.25f,
                LongG = -0.22f
            };

            var sSig = sportCond.Update(in f, t, 0.01);
            var sDec = sportPlanner.Evaluate(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = f, Signals = sSig, Settings = sportSettings, Profile = sportProfile,
                Curves = sportCurves, Learner = learner, Holds = TcuHoldFlags.Braking,
                LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6, EffectiveMode = TcuMode.Sport
            });
            if (sDec.Kind == ShiftDecisionKind.Down)
            {
                sportDownshifted = true;
            }

            var tSig = trackCond.Update(in f, t, 0.01);
            var tDec = trackPlanner.Evaluate(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = f, Signals = tSig, Settings = trackSettings, Profile = trackProfile,
                Curves = trackCurves, Learner = learner, Holds = TcuHoldFlags.Braking,
                LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6, EffectiveMode = TcuMode.Track
            });
            if (tDec.Kind == ShiftDecisionKind.Down)
            {
                trackDownshifted = true;
            }
        }

        Assert.False(sportDownshifted, "Sport mode should not aggressively downshift to 63.5% RPM on light street braking.");
        Assert.True(trackDownshifted, "Track mode should still downshift aggressively under braking.");
    }
}
