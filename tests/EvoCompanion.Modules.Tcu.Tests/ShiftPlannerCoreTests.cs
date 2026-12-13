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
}
