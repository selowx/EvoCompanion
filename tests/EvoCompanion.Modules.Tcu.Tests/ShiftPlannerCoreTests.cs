using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using EvoCompanion.Telemetry.Mock;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class ShiftPlannerCoreTests
{
    private static GearRatioLearner CreateMockCarLearner()
    {
        var learner = new GearRatioLearner();
        learner.LoadPersisted(new Dictionary<int, float>
        {
            [1] = 112.86f,
            [2] = 68.97f,
            [3] = 50.16f,
            [4] = 39.19f,
            [5] = 31.35f,
            [6] = 25.71f
        });
        learner.SetSessionMaxGear(6);
        return learner;
    }

    [Fact]
    public void Evaluate_ComfortL03ConstantAccel_UpshiftsNearU03()
    {
        var settings = new TcuSettings { Mode = TcuMode.Comfort };
        var profile = settings.GetProfile(TcuMode.Comfort);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateMockCarLearner();
        var conditioner = new SignalConditioner();
        var planner = new ShiftPlanner();

        var expectedU = curves.EvaluateUp(0.30f); // ~0.384

        var frames = new ScenarioBuilder()
            .At(100.0)
            .StartWith(new TelemetryFrame
            {
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 3,
                MaxRpm = 7500f,
                Throttle = 0.30f,
                SpeedKmh = 45f,
                Rpm = 45f * 50.16f
            })
            .Ramp(8.0, (f, p) =>
            {
                var spd = 45f + p * 35f; // gentle ramp in 3rd (r: 0.301 -> 0.535; K4/K3 = 0.781 so r_proj clears hysteresis at U(0.3))
                return f with { SpeedKmh = spd, Rpm = spd * 50.16f, Throttle = 0.30f };
            })
            .Build();

        ShiftDecision? upshift = null;
        float rAtUpshift = 0f;

        for (var i = 0; i < frames.Count; i++)
        {
            var f = frames[i];
            var sig = conditioner.Update(in f, f.Timestamp, 0.01);
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = f.Timestamp,
                Dt = 0.01,
                Frame = f,
                Signals = sig,
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                ExecutorBusy = false,
                LastShiftTime = -10.0,
                LastUpshiftTime = -10.0,
                MaxGear = 6
            });

            if (dec.Kind == ShiftDecisionKind.Up)
            {
                upshift = dec;
                rAtUpshift = f.Rpm / f.MaxRpm;
                break;
            }
        }

        Assert.NotNull(upshift);
        Assert.Equal(ShiftDecisionReason.Upshift, upshift.Value.Reason);
        Assert.InRange(Math.Abs(rAtUpshift - expectedU), 0f, 0.02f);
    }

    [Fact]
    public void Evaluate_UpshiftBlockedWhenProjectedRpmLandsBelowHysteresisBand()
    {
        var settings = new TcuSettings { Mode = TcuMode.Comfort };
        var profile = settings.GetProfile(TcuMode.Comfort);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = new GearRatioLearner();
        // Huge gap between gear 1 and gear 2 so r_proj(2) lands below D(L)+H_up
        learner.LoadPersisted(new Dictionary<int, float> { [1] = 100f, [2] = 40f });
        var conditioner = new SignalConditioner();
        var planner = new ShiftPlanner();

        var frames = new ScenarioBuilder()
            .At(100.0)
            .Hold(1.0, f => f with { Gear = 1, SpeedKmh = 32f, Rpm = 3200f, MaxRpm = 7500f, Throttle = 0.30f })
            .Build();

        foreach (var f in frames)
        {
            var sig = conditioner.Update(in f, f.Timestamp, 0.01);
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = f.Timestamp,
                Dt = 0.01,
                Frame = f,
                Signals = sig,
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                LastShiftTime = -10.0,
                LastUpshiftTime = -10.0,
                MaxGear = 6
            });

            Assert.Equal(ShiftDecisionKind.None, dec.Kind);
        }
    }

    [Fact]
    public void Evaluate_DownshiftBlockedWhenProjectedRpmExceedsOverRev()
    {
        var settings = new TcuSettings { Mode = TcuMode.Track };
        var profile = settings.GetProfile(TcuMode.Track);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = new GearRatioLearner();
        // Gear 2 ratio is 2.2x gear 3 -> r=0.50 in 3rd projects to r=1.10 > rOverRev (0.95) in 2nd!
        learner.LoadPersisted(new Dictionary<int, float> { [2] = 110f, [3] = 50f });
        var conditioner = new SignalConditioner();
        var planner = new ShiftPlanner();

        var frames = new ScenarioBuilder()
            .At(100.0)
            .Hold(1.0, f => f with { Gear = 3, SpeedKmh = 75f, Rpm = 3750f, MaxRpm = 7500f, Throttle = 0.50f })
            .Build();

        foreach (var f in frames)
        {
            var sig = conditioner.Update(in f, f.Timestamp, 0.01);
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = f.Timestamp,
                Dt = 0.01,
                Frame = f,
                Signals = sig,
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                LastShiftTime = -10.0,
                LastUpshiftTime = -10.0,
                MaxGear = 6
            });

            Assert.NotEqual(ShiftDecisionKind.Down, dec.Kind);
        }
    }

    [Fact]
    public void Evaluate_LimiterGuard_FiresAfter015SecondsEvenUnderHold()
    {
        var settings = new TcuSettings { Mode = TcuMode.Sport };
        var profile = settings.GetProfile(TcuMode.Sport);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateMockCarLearner();
        var conditioner = new SignalConditioner();
        var planner = new ShiftPlanner();

        var frames = new ScenarioBuilder()
            .At(100.0)
            .Hold(0.30, f => f with { Gear = 2, SpeedKmh = 108f, Rpm = 7420f, MaxRpm = 7500f, Throttle = 1.0f })
            .Build();

        double? firedAt = null;
        foreach (var f in frames)
        {
            var sig = conditioner.Update(in f, f.Timestamp, 0.01);
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = f.Timestamp,
                Dt = 0.01,
                Frame = f,
                Signals = sig,
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                Holds = TcuHoldFlags.Cornering, // Limiter overrides holds!
                LastShiftTime = -10.0,
                LastUpshiftTime = -10.0,
                MaxGear = 6
            });

            if (dec.Kind == ShiftDecisionKind.Up && dec.Reason == ShiftDecisionReason.LimiterGuard)
            {
                firedAt = f.Timestamp;
                break;
            }
        }

        Assert.NotNull(firedAt);
        Assert.InRange(firedAt.Value, 0.145, 0.17);
    }

    [Fact]
    public void Evaluate_AntiHunting_ThrottleOscillatingOnShiftBoundaryFor20s_AtMostOneShift()
    {
        var settings = new TcuSettings { Mode = TcuMode.Comfort };
        var profile = settings.GetProfile(TcuMode.Comfort);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateMockCarLearner();
        var conditioner = new SignalConditioner();
        var planner = new ShiftPlanner();

        // Constant speed 72 km/h in gear 3: r = 72 * 50.16 / 7500 = 0.4815, right on Comfort U(0.50) = 0.48!
        var gear = 3;
        var lastShift = -10.0;
        var lastUp = -10.0;
        var shiftCount = 0;
        const double dt = 0.01;

        for (var i = 0; i < 2000; i++) // 20 seconds
        {
            var t = i * dt;
            var throttle = 0.50f + 0.05f * MathF.Sin((float)(2.0 * Math.PI * 1.0 * t)); // 0.45 <-> 0.55 at 1 Hz
            learner.TryGetValidRatio(gear, out var k);
            var f = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = gear,
                SpeedKmh = 72f,
                Rpm = 72f * k,
                MaxRpm = 7500f,
                Throttle = throttle
            };

            var sig = conditioner.Update(in f, t, dt);
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t,
                Dt = dt,
                Frame = f,
                Signals = sig,
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                LastShiftTime = lastShift,
                LastUpshiftTime = lastUp,
                MaxGear = 6
            });

            if (dec.Kind == ShiftDecisionKind.Up)
            {
                gear++;
                lastShift = t;
                lastUp = t;
                shiftCount++;
            }
            else if (dec.Kind == ShiftDecisionKind.Down)
            {
                gear--;
                lastShift = t;
                shiftCount++;
            }
        }

        Assert.True(shiftCount <= 1, $"Expected <= 1 shift on boundary oscillation, got {shiftCount}.");
    }

    [Fact]
    public void Evaluate_NativeRpmLimiterFlag_FiresFastLimiterGuardEvenBelowMaxRpmRatio()
    {
        var settings = new TcuSettings { Mode = TcuMode.Sport };
        var profile = settings.GetProfile(TcuMode.Sport);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateMockCarLearner();
        var conditioner = new SignalConditioner();
        var planner = new ShiftPlanner();

        // Soft rev-cut at r = 0.92 with native AC EVO RpmLimiterActive = true
        ShiftDecision decision = ShiftDecision.None();
        double? firedAt = null;
        for (var i = 0; i < 12; i++)
        {
            var t = i * 0.01;
            var f = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                SpeedKmh = 100f,
                Rpm = 6900f,
                MaxRpm = 7500f,
                Throttle = 1.0f,
                RpmLimiterActive = true
            };
            var sig = conditioner.Update(in f, t, 0.01);
            decision = planner.Evaluate(new PlannerInput
            {
                Time = t,
                Dt = 0.01,
                Frame = f,
                Signals = sig,
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                Holds = TcuHoldFlags.Cornering,
                LastShiftTime = -10.0,
                LastUpshiftTime = -10.0,
                MaxGear = 6
            });
            if (decision.Kind == ShiftDecisionKind.Up)
            {
                firedAt = t;
                break;
            }
        }

        Assert.Equal(ShiftDecisionReason.LimiterGuard, decision.Reason);
        Assert.NotNull(firedAt);
        Assert.InRange(firedAt.Value, 0.04, 0.07);
    }

    [Fact]
    public void Evaluate_Kickdown_BlockedDuringSlipAndCappedToOneGearWhileCornering()
    {
        var settings = new TcuSettings { Mode = TcuMode.Track };
        var profile = settings.GetProfile(TcuMode.Track);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateMockCarLearner();
        var planner = new ShiftPlanner();

        var frame = new TelemetryFrame
        {
            Timestamp = 1.0,
            Status = GameStatus.Live,
            IsFresh = true,
            Gear = 6,
            SpeedKmh = 95f,
            Rpm = 95f * 25.71f,
            MaxRpm = 7500f,
            Throttle = 1.0f
        };

        var cornerSignals = new ConditionedSignals(
            Load: 0.9f,
            Load010Ago: 0.3f,
            ThrottleDot: 7f,
            Throttle010Ago: 0.3f,
            RpmDot: 0f,
            Cornering: true,
            Braking: false,
            SteerAbsDeg: 40f);

        // During wheelspin -> kickdown completely inhibited
        var slipDecision = planner.Evaluate(new PlannerInput
        {
            Time = 1.0,
            Dt = 0.01,
            Frame = frame,
            Signals = cornerSignals with { Cornering = false },
            Settings = settings,
            Profile = profile,
            Curves = curves,
            Learner = learner,
            SlipActive = true,
            KickdownSteps = 3,
            LastShiftTime = -10.0,
            LastUpshiftTime = -10.0,
            MaxGear = 6
        });
        Assert.NotEqual(ShiftDecisionReason.Kickdown, slipDecision.Reason);

        // Mid-corner without slip -> multi-gear kickdown capped to 1 gear
        var cornerDecision = planner.Evaluate(new PlannerInput
        {
            Time = 1.0,
            Dt = 0.01,
            Frame = frame,
            Signals = cornerSignals,
            Settings = settings,
            Profile = profile,
            Curves = curves,
            Learner = learner,
            SlipActive = false,
            KickdownSteps = 3,
            LastShiftTime = -10.0,
            LastUpshiftTime = -10.0,
            MaxGear = 6
        });
        Assert.Equal(ShiftDecisionKind.Down, cornerDecision.Kind);
        Assert.Equal(ShiftDecisionReason.Kickdown, cornerDecision.Reason);
        Assert.Equal(1, cornerDecision.Steps);
    }

    [Fact]
    public void Evaluate_RoadGradePitch_DelaysUphillUpshiftAndTriggersDownhillEngineBraking()
    {
        var settings = new TcuSettings { Mode = TcuMode.Comfort, GradeCompensationEnabled = true };
        var profile = settings.GetProfile(TcuMode.Comfort);
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = CreateMockCarLearner();
        var plannerFlat = new ShiftPlanner();
        var plannerHill = new ShiftPlanner();

        var sigCruise = new ConditionedSignals(
            Load: 0.30f,
            Load010Ago: 0.30f,
            ThrottleDot: 0f,
            Throttle010Ago: 0.30f,
            RpmDot: 0f,
            Cornering: false,
            Braking: false,
            SteerAbsDeg: 0f);

        // U(0.30) in Comfort is ~0.384. Place r = 0.405 (just above flat U, below uphill-biased U ~ 0.431)
        var baseFrame = new TelemetryFrame
        {
            Status = GameStatus.Live,
            IsFresh = true,
            Gear = 3,
            SpeedKmh = 60.5f,
            Rpm = 60.5f * 50.16f, // r = 0.4046
            MaxRpm = 7500f,
            Throttle = 0.30f,
            LongG = 0.0f
        };

        var flatUpshifted = false;
        var uphillUpshifted = false;
        for (var i = 0; i < 40; i++)
        {
            var t = i * 0.01;
            var decFlat = plannerFlat.Evaluate(new PlannerInput
            {
                Time = t,
                Dt = 0.01,
                Frame = baseFrame with { Timestamp = t, PitchRad = 0.0f },
                Signals = sigCruise,
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                LastShiftTime = -10.0,
                LastUpshiftTime = -10.0,
                MaxGear = 6
            });
            if (decFlat.Kind == ShiftDecisionKind.Up)
            {
                flatUpshifted = true;
            }

            // 12% uphill climb (~0.12 rad nose-up)
            var decHill = plannerHill.Evaluate(new PlannerInput
            {
                Time = t,
                Dt = 0.01,
                Frame = baseFrame with { Timestamp = t, PitchRad = 0.12f },
                Signals = sigCruise,
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                LastShiftTime = -10.0,
                LastUpshiftTime = -10.0,
                MaxGear = 6
            });
            if (decHill.Kind == ShiftDecisionKind.Up)
            {
                uphillUpshifted = true;
            }
        }

        Assert.True(flatUpshifted, "Expected flat road to upshift at r=0.405.");
        Assert.False(uphillUpshifted, "Expected steep uphill pitch to hold gear and prevent lugging.");
        Assert.True(plannerHill.LastUpThreshold > plannerFlat.LastUpThreshold + 0.03f);

        // Steep downhill coasting (-12% grade, throttle = 0): raises downshift threshold for engine braking
        var plannerDownhill = new ShiftPlanner();
        var sigCoast = sigCruise with { Load = 0.0f, Load010Ago = 0.0f, Throttle010Ago = 0.0f };
        var downhillDownshifted = false;
        for (var i = 0; i < 50; i++)
        {
            var t = i * 0.01;
            // Gear 4 at 42 km/h: r = 42*39.19/7500 = 0.219 (above flat D(0)=0.18, below downhill-biased D ~ 0.235)
            var fDown = baseFrame with
            {
                Timestamp = t,
                Gear = 4,
                SpeedKmh = 42f,
                Rpm = 42f * 39.19f,
                Throttle = 0.0f,
                LongG = 0.0f,
                PitchRad = -0.12f
            };
            var dec = plannerDownhill.Evaluate(new PlannerInput
            {
                Time = t,
                Dt = 0.01,
                Frame = fDown,
                Signals = sigCoast,
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                LastShiftTime = -10.0,
                LastUpshiftTime = -10.0,
                MaxGear = 6
            });
            if (dec.Kind == ShiftDecisionKind.Down)
            {
                downhillDownshifted = true;
                break;
            }
        }

        Assert.True(downhillDownshifted, "Expected steep downhill coasting to downshift earlier for engine braking.");
    }

    [Fact]
    public void Evaluate_LaunchWheelspinIn2ndAtLowSpeed_BlocksPrematureShiftTo3rd_WhileAllowing1To2AndGripRedline()
    {
        var settings = new TcuSettings { Mode = TcuMode.Sport };
        var profile = settings.GetProfile(TcuMode.Sport);
        var curves = profile.CreateEffectiveCurves();
        var learner = CreateMockCarLearner(); // K1=112.86, K2=68.97, K3=50.16
        var planner = new ShiftPlanner();
        var sigFull = new ConditionedSignals(1.0f, 1.0f, 0f, 1.0f, 0f, false, false, 0f);

        // 1) In 2nd gear at 45 km/h with heavy wheelspin hitting limiter (rEff=0.414, rProj(3)=0.301 < D(1)=0.58):
        // MUST hold 2nd instead of prematurely shifting 2 -> 3 and immediately downshifting 3 -> 2!
        for (var i = 0; i < 60; i++)
        {
            var t = i * 0.01;
            var fSpin2 = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                SpeedKmh = 45f,
                Rpm = 7450f,
                MaxRpm = 7500f,
                Throttle = 1.0f,
                RpmLimiterActive = true
            };
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = fSpin2, Signals = sigFull, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = TcuHoldFlags.Slip, SlipActive = true,
                LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6, EffectiveMode = TcuMode.Sport
            });
            Assert.Equal(ShiftDecisionKind.None, dec.Kind);
        }

        // 2) In 1st gear at 45 km/h with sustained wheelspin on limiter (rProj(2)=0.414 >= 0.28):
        // After 0.35 s wheelspin dwell, cleanly upshifts 1 -> 2 to hook up traction!
        var planner1 = new ShiftPlanner();
        double? shift1To2At = null;
        for (var i = 0; i < 45; i++)
        {
            var t = i * 0.01;
            var fSpin1 = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 1,
                SpeedKmh = 45f,
                Rpm = 7450f,
                MaxRpm = 7500f,
                Throttle = 1.0f,
                RpmLimiterActive = true
            };
            var dec = planner1.Evaluate(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = fSpin1, Signals = sigFull, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, Holds = TcuHoldFlags.Slip, SlipActive = true,
                LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6, EffectiveMode = TcuMode.Sport
            });
            if (dec.Kind == ShiftDecisionKind.Up)
            {
                shift1To2At = t;
                break;
            }
        }

        Assert.NotNull(shift1To2At);
        Assert.InRange(shift1To2At.Value, 0.34, 0.38);

        // 3) Once hooked up in 2nd at real redline (107 km/h, SlipActive=false), native limiter shifts crisply in 0.05 s
        var plannerGrip = new ShiftPlanner();
        double? gripShiftAt = null;
        for (var i = 0; i < 15; i++)
        {
            var t = i * 0.01;
            var fGrip2 = new TelemetryFrame
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                SpeedKmh = 107f,
                Rpm = 7420f,
                MaxRpm = 7500f,
                Throttle = 1.0f,
                RpmLimiterActive = true
            };
            var dec = plannerGrip.Evaluate(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = fGrip2, Signals = sigFull, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, SlipActive = false,
                LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6, EffectiveMode = TcuMode.Sport
            });
            if (dec.Kind == ShiftDecisionKind.Up)
            {
                gripShiftAt = t;
                break;
            }
        }

        Assert.NotNull(gripShiftAt);
        Assert.InRange(gripShiftAt.Value, 0.04, 0.07);
    }
}
