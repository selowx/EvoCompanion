using System.Text.Json.Nodes;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Timing;
using EvoCompanion.Modules.Tcu.Logic;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class WideVehicleAndFeaturesTests
{
    private sealed class RecordingSink : IActionSink
    {
        public List<string> Pulses { get; } = new();
        private long _id;
        public long Pulse(string id, int? ms = null) { Pulses.Add(id); return ++_id; }
        public long Hold(string id) => ++_id;
        public long Release(string id) => ++_id;
        public long SetAxis(string id, float v) => ++_id;
        public void ReleaseAll() { }
    }

    private sealed class NoOpWriter : ISettingsWriter
    {
        public void SetCarValue(string section, string key, JsonNode? value) { }
    }

    [Theory]
    // Road / supercars / hypercars -> NOT race cars (TCU auto-enabled)
    [InlineData("vw_golf_gti", "Volkswagen Golf 8 GTI Clubsport", false)]
    [InlineData("bmw_m5", "BMW M5 CS", false)]
    [InlineData("mercedes_amg_gt_63", "Mercedes-AMG GT 63", false)]
    [InlineData("ferrari_daytona_sp3", "Ferrari Daytona SP3", false)]
    [InlineData("audi_rs6_avant", "Audi RS 6 Avant", false)]
    [InlineData("porsche_911_gt3_rs", "Porsche 911 GT3 RS", false)]
    [InlineData("porsche_911_gt3", "Porsche 911 GT3 (992)", false)]
    [InlineData("porsche_718_cayman_gt4_rs", "Porsche 718 Cayman GT4 RS", false)]
    // Dedicated race cars -> Race cars (TCU auto-disabled)
    [InlineData("ferrari_296_gt3", "Ferrari 296 GT3", true)]
    [InlineData("bmw_m4_gt3", "BMW M4 GT3", true)]
    [InlineData("porsche_911_gt3_cup", "Porsche 911 GT3 Cup (992)", true)]
    [InlineData("mercedes_amg_gt3_evo", "Mercedes-AMG GT3 Evo", true)]
    [InlineData("mercedes_amg_gt2", "Mercedes-AMG GT2", true)]
    [InlineData("ferrari_sf25", "Ferrari SF-25", true)]
    [InlineData("ferrari_f2004", "Ferrari F2004", true)]
    [InlineData("lamborghini_huracan_st", "Lamborghini Huracan Super Trofeo", true)]
    [InlineData("audi_rs3_lms", "Audi RS 3 LMS TCR", true)]
    [InlineData("mazda_mx5_cup", "Mazda MX-5 Cup", true)]
    [InlineData("bmw_m2_cs_racing", "BMW M2 CS Racing", true)]
    [InlineData("porsche_718_cayman_gt4_clubsport", "Porsche 718 Cayman GT4 Clubsport", true)]
    public void CarCategoryClassifier_ClassifiesRoadHypercarsAndRaceCarsAccurately(
        string carId,
        string displayName,
        bool expectedRaceCar)
    {
        Assert.Equal(expectedRaceCar, CarCategoryClassifier.IsRaceCar(carId, displayName));
        Assert.Equal(!expectedRaceCar, CarCategoryClassifier.ShouldEnableTcu(CarTcuPolicy.AutoDetect, carId, displayName));
        Assert.True(CarCategoryClassifier.ShouldEnableTcu(CarTcuPolicy.AlwaysEnable, carId, displayName));
        Assert.False(CarCategoryClassifier.ShouldEnableTcu(CarTcuPolicy.AlwaysDisable, carId, displayName));
    }

    [Fact]
    public void TcuModule_AutoDetectRaceCar_EntersDisabledForCarAndEmitsZeroShifts()
    {
        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diag = new DiagnosticsHub(clock);
        var sink = new RecordingSink();
        var settingsView = new LayeredSettingsView(() => new JsonObject(), () => null);
        var host = new ModuleHost(clock, hub, _ => sink, diag, settingsView, new NoOpWriter(), NullLoggerFactory.Instance);
        host.Add(new TcuModule());
        host.StartAll();

        hub.PublishSession(new SessionInfo("ferrari_296_gt3", "Ferrari 296 GT3", "suzuka", 8000f, 6, null));

        for (var i = 0; i < 60; i++)
        {
            clock.Advance(0.02);
            hub.Publish(TelemetryFrame.Empty with
            {
                Sequence = i + 1,
                Timestamp = clock.Now,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                Rpm = 7950f,
                MaxRpm = 8000f,
                SpeedKmh = 130f,
                Throttle = 1.0f,
                RpmLimiterActive = true
            });
            host.Tick();
        }

        Assert.Empty(sink.Pulses);
        Assert.True(diag.TryGet<TcuDiagnostics>(TcuModule.ModuleId, out var d) && d is not null);
        Assert.Equal(TcuState.DisabledForCar, d.State);
        Assert.True(d.IsRaceCarAutoDetected);
    }

    [Fact]
    public void WideVehicles_NineSpeedAmgGt63_Supports9thGearRelaxedLaunch1To2AndOverdriveKickdown()
    {
        // 9-speed AMG GT 63 ratios (deep 1->2 step: K2/K1 = 0.61)
        var learner = new GearRatioLearner();
        learner.SetSessionMaxGear(9);
        learner.LoadPersisted(new Dictionary<int, float>
        {
            [1] = 115f, [2] = 70f, [3] = 52f, [4] = 40f, [5] = 32f,
            [6] = 26f, [7] = 21.5f, [8] = 18.0f, [9] = 15.2f
        });
        Assert.Equal(9, learner.MaxGear);

        var settings = new TcuSettings { Mode = TcuMode.Comfort };
        var profile = settings.GetProfile(TcuMode.Comfort);
        var curves = profile.CreateEffectiveCurves();
        var planner = new ShiftPlanner();

        // 1) Launch gear 1->2 at light 25% throttle (U=0.36, D=0.22):
        // At r = 0.405 (2,835 RPM on 7,000 RPM car), rProj(2) = 0.405 * (70/115) = 0.2465 >= D + 0.025 (0.245)
        // With old HUp=0.06 (0.28), this would have been blocked until 3,220 RPM!
        var sigLight = new ConditionedSignals(0.25f, 0.25f, 0f, 0.25f, 0f, false, false, 0f);
        var upshiftedOutOfFirst = false;
        for (var i = 0; i < 40; i++)
        {
            var t = i * 0.01;
            var f = TelemetryFrame.Empty with
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 1,
                SpeedKmh = 24.65f,
                Rpm = 24.65f * 115f,
                MaxRpm = 7000f,
                Throttle = 0.25f
            };
            var dec = planner.Evaluate(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = f, Signals = sigLight, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 9
            });
            if (dec.Kind == ShiftDecisionKind.Up)
            {
                upshiftedOutOfFirst = true;
                break;
            }
        }

        Assert.True(upshiftedOutOfFirst, "Expected relaxed 1->2 launch hysteresis to allow smooth upshift out of 1st.");

        // 2) Can upshift from 8th into 9th gear!
        var planner9 = new ShiftPlanner();
        var upshiftedTo9 = false;
        for (var i = 0; i < 40; i++)
        {
            var t = i * 0.01;
            var f = TelemetryFrame.Empty with
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 8,
                SpeedKmh = 160f,
                Rpm = 160f * 18.0f, // r = 0.411 > U(0.25)=0.36
                MaxRpm = 7000f,
                Throttle = 0.25f
            };
            var dec = planner9.Evaluate(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = f, Signals = sigLight, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 9
            });
            if (dec.Kind == ShiftDecisionKind.Up)
            {
                upshiftedTo9 = true;
                break;
            }
        }

        Assert.True(upshiftedTo9, "Expected 9-speed car to upshift from 8th into 9th.");

        // 3) Overdrive kickdown from 9th gear in Comfort gets +1 skip boost (9 -> 6 = 3 gears)
        var kd = new KickdownDetector();
        var sigStab = new ConditionedSignals(0.4f, 0.2f, 6f, 0.2f, 0f, false, false, 0f);
        var f9Floor = TelemetryFrame.Empty with
        {
            Timestamp = 1.0,
            Status = GameStatus.Live,
            IsFresh = true,
            Gear = 9,
            SpeedKmh = 110f,
            Rpm = 110f * 15.2f, // 1672 rpm; 6th projects to 110*26/7000 = 0.409 <= 0.80
            MaxRpm = 7000f,
            Throttle = 1.0f
        };
        var skipSteps = kd.Evaluate(in f9Floor, in sigStab, profile, settings, learner, 1.0, -10.0);
        Assert.Equal(3, skipSteps);
    }

    [Fact]
    public void WideVehicles_DaytonaSp3_AdaptiveModeTriggersOnForwardGAtModerateThrottle()
    {
        var adaptive = new AdaptiveModeController();
        var settings = new TcuSettings { AdaptiveModeEnabled = true, AdaptiveRelaxSeconds = 15.0 };

        // 840 hp Daytona SP3 pulling 0.65 g forward acceleration at only 50% throttle
        var mode = TcuMode.Comfort;
        for (var i = 0; i < 150; i++)
        {
            var f = TelemetryFrame.Empty with
            {
                Status = GameStatus.Live,
                IsFresh = true,
                SpeedKmh = 120f,
                Throttle = 0.50f,
                LongG = 0.65f,
                LatG = 0.05f
            };
            mode = adaptive.Evaluate(TcuMode.Comfort, in f, settings, 0.01);
        }

        Assert.Equal(TcuMode.Sport, mode);
    }

    [Fact]
    public void AggressivenessOffset_ShiftsCurvesAndRBrakeWhilePreservingMinGapAndReverseDriveMode()
    {
        var baseComfort = TcuModeProfile.CreateComfort();
        var calmProfile = baseComfort with { AggressivenessOffset = -0.10f };
        var aggProfile = baseComfort with { AggressivenessOffset = +0.10f };

        var baseCurves = baseComfort.CreateEffectiveCurves();
        var calmCurves = calmProfile.CreateEffectiveCurves();
        var aggCurves = aggProfile.CreateEffectiveCurves();

        Assert.True(calmCurves.EvaluateUp(0.50f) < baseCurves.EvaluateUp(0.50f));
        Assert.True(aggCurves.EvaluateUp(0.50f) > baseCurves.EvaluateUp(0.50f));
        Assert.True(aggCurves.EvaluateUp(0.50f) - aggCurves.EvaluateDown(0.50f) >= ShiftCurves.MinGap - 1e-4f);
        Assert.True(aggProfile.EffectiveRBrake(0.95f) > baseComfort.EffectiveRBrake(0.95f));
        Assert.True(aggProfile.EffectiveDwellUp < baseComfort.EffectiveDwellUp);

        // Reverse drive mode order: index 0 of 4 maps to Track instead of Comfort
        Assert.True(GameDriveModeMapper.TryMap(null, 0, 4, out var normal0, reverseIndexOrder: false));
        Assert.Equal(TcuMode.Comfort, normal0);

        Assert.True(GameDriveModeMapper.TryMap(null, 0, 4, out var rev0, reverseIndexOrder: true));
        Assert.Equal(TcuMode.Track, rev0);
    }

    [Fact]
    public void CruiseDetector_EngagesOnSteadyFlatHighwayAndExitsOnUphillOrTrack()
    {
        var cruise = new CruiseDetector();
        var settings = new TcuSettings { CruiseDetectionEnabled = true };
        var calmSig = new ConditionedSignals(0.18f, 0.18f, 0.0f, 0.18f, 0f, false, false, 0f);

        // 4.2 s steady flat cruise at 100 km/h -> engages
        var cruising = false;
        for (var i = 0; i < 420; i++)
        {
            var f = TelemetryFrame.Empty with
            {
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 6,
                SpeedKmh = 100f,
                Throttle = 0.18f,
                LatG = 0.02f,
                LongG = 0.01f,
                PitchRad = 0.0f
            };
            cruising = cruise.Update(TcuMode.Comfort, in f, in calmSig, slipActive: false, settings, 0.01);
        }

        Assert.True(cruising);
        Assert.Equal(-0.05f, CruiseDetector.GetUpshiftBias(TcuMode.Comfort, true), 4);
        Assert.Equal(0.0f, CruiseDetector.GetUpshiftBias(TcuMode.Track, true), 4);

        // Encounter steep uphill (+8% grade) -> exits cruise immediately
        var uphillFrame = TelemetryFrame.Empty with
        {
            Status = GameStatus.Live,
            IsFresh = true,
            Gear = 6,
            SpeedKmh = 100f,
            Throttle = 0.18f,
            PitchRad = 0.08f
        };
        Assert.False(cruise.Update(TcuMode.Comfort, in uphillFrame, in calmSig, slipActive: false, settings, 0.01));
    }

    [Fact]
    public void ManualTempProtection_UpshiftsAtRedlineAndDownshiftsOnAnySpeedLug_WithoutAffectingDriftOrManualLocked()
    {
        var learner = new GearRatioLearner();
        learner.LoadPersisted(new Dictionary<int, float>
        {
            [1] = 112f, [2] = 69f, [3] = 50f, [4] = 39f, [5] = 31f, [6] = 25f
        });
        learner.SetSessionMaxGear(6);

        var settings = new TcuSettings
        {
            ManualTempLimiterProtection = true,
            ManualTempAntiLugEnabled = true,
            ManualLockedAntiStallEnabled = false
        };
        var profile = settings.GetProfile(TcuMode.Sport);
        var curves = profile.CreateEffectiveCurves();
        var planner = new ShiftPlanner();

        // 1) Redline protection in ManualTemp at 97.6% RPM (after 0.10 s dwell)
        ShiftDecision limDec = ShiftDecision.None();
        for (var i = 0; i < 15; i++)
        {
            var t = i * 0.01;
            var f = TelemetryFrame.Empty with
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 3,
                SpeedKmh = 185f,
                Rpm = 9272f, // 97.6% of 9,500 RPM Daytona SP3
                MaxRpm = 9500f,
                Throttle = 1.0f
            };
            limDec = planner.EvaluateManualTempProtection(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = f, Signals = default, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
            });
            if (limDec.Kind == ShiftDecisionKind.Up)
            {
                break;
            }
        }

        Assert.Equal(ShiftDecisionKind.Up, limDec.Kind);
        Assert.Equal(ShiftDecisionReason.ManualLimiterGuard, limDec.Reason);

        // 2) DriftHold disables ManualTemp redline protection
        var driftPlanner = new ShiftPlanner();
        for (var i = 0; i < 20; i++)
        {
            var t = i * 0.01;
            var f = TelemetryFrame.Empty with
            {
                Timestamp = t, Status = GameStatus.Live, IsFresh = true, Gear = 2, SpeedKmh = 90f,
                Rpm = 9450f, MaxRpm = 9500f, Throttle = 1.0f, RpmLimiterActive = true
            };
            var d = driftPlanner.EvaluateManualTempProtection(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = f, Signals = default, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, DriftHold = true, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
            });
            Assert.Equal(ShiftDecisionKind.None, d.Kind);
        }

        // 3) Any-speed anti-lug in ManualTemp: 6th gear at 42 km/h (1,050 RPM on 6,500 RPM Golf GTI -> r=0.161 < 0.177)
        var lugPlanner = new ShiftPlanner();
        ShiftDecision lugDec = ShiftDecision.None();
        for (var i = 0; i < 45; i++)
        {
            var t = i * 0.01;
            var f = TelemetryFrame.Empty with
            {
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 6,
                SpeedKmh = 42f,
                Rpm = 42f * 25f, // 1,050 RPM
                MaxRpm = 6500f,
                Throttle = 0.30f
            };
            lugDec = lugPlanner.EvaluateManualTempProtection(new PlannerInput
            {
                Time = t, Dt = 0.01, Frame = f, Signals = default, Settings = settings, Profile = profile,
                Curves = curves, Learner = learner, LastShiftTime = -10, LastUpshiftTime = -10, MaxGear = 6
            });
            if (lugDec.Kind == ShiftDecisionKind.Down)
            {
                break;
            }
        }

        Assert.Equal(ShiftDecisionKind.Down, lugDec.Kind);
        Assert.Equal(ShiftDecisionReason.AntiLug, lugDec.Reason);
    }

    [Fact]
    public void SingleSpeedEv_AutoDisablesTcu_AndTcuSettingsClampSanitizesInvalidValues()
    {
        Assert.True(CarCategoryClassifier.IsSingleSpeedEv("alfa_romeo_junior_elettrica", "Alfa Romeo Junior Veloce Elettrica"));
        Assert.True(CarCategoryClassifier.IsSingleSpeedEv("alpine_a290_beta", "Alpine A290_β"));
        Assert.False(CarCategoryClassifier.ShouldEnableTcu(CarTcuPolicy.AutoDetect, "alfa_romeo_junior_elettrica", "Alfa Romeo Junior Veloce Elettrica"));
        Assert.False(CarCategoryClassifier.ShouldEnableTcu(CarTcuPolicy.AutoDetect, "unknown_ev", "Unknown EV", sessionMaxGear: 1));

        var bad = new TcuSettings
        {
            HUp = -1f,
            HDn = 5f,
            ROverRev = 2.0f,
            PulseMs = 5000,
            FallbackRatioStep = 0.0f,
            VStopKmh = float.NaN
        }.Clamp();

        Assert.InRange(bad.HUp, 0.01f, 0.25f);
        Assert.InRange(bad.HDn, 0.01f, 0.25f);
        Assert.InRange(bad.ROverRev, 0.75f, 0.99f);
        Assert.InRange(bad.PulseMs, 20, 120);
        Assert.InRange(bad.FallbackRatioStep, 0.55f, 0.95f);
        Assert.Equal(8.0f, bad.VStopKmh);
    }

    [Fact]
    public void ShiftExecutor_DroppedActionFeedback_DoesNotLearnFalseMaxGearOrSuspend()
    {
        var executor = new ShiftExecutor();
        var sink = new RecordingSink();
        var settings = new TcuSettings { ConfirmTimeout = 0.50 };
        int? learnedMax = null;

        // Simulate 3 consecutive upshift pulses dropped by ForegroundGate (alt-tab)
        for (var i = 0; i < 3; i++)
        {
            var t = 1.0 + i * 1.0;
            Assert.True(executor.TryStart(new ShiftDecision(ShiftDecisionKind.Up, 1, ShiftDecisionReason.Upshift), 3, t, settings, sink));
            Assert.True(executor.IsPending);

            // Dispatcher reports Dropped (RequestId = i + 1)
            executor.ProcessFeedback([new ActionFeedback(i + 1, ShiftExecutor.ActionShiftUp, ActionResult.Dropped, "Foreground", t + 0.01)]);
            executor.Update(3, t + 0.02, settings, sink, null, g => learnedMax = g);

            Assert.False(executor.IsPending);
            Assert.False(executor.IsSuspended(t + 0.05));
            Assert.Null(learnedMax);
        }
    }

    [Fact]
    public void TcuModule_SyncedTrackMode_PreservedAcrossBackgroundProfileSavesAndTransientBlankName()
    {
        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diag = new DiagnosticsHub(clock);
        var sink = new RecordingSink();
        var globalModules = new JsonObject();
        var carModules = new JsonObject();
        var settingsView = new LayeredSettingsView(() => globalModules, () => carModules);

        // Simulate real ProfileManager behavior: SetCarValue mutates car profile and invalidates LayeredSettingsView
        var writer = new CallbackWriter((section, key, val) =>
        {
            if (carModules[section] is not JsonObject sec)
            {
                sec = new JsonObject();
                carModules[section] = sec;
            }

            sec[key] = val?.DeepClone();
            settingsView.Invalidate();
        });

        var host = new ModuleHost(clock, hub, _ => sink, diag, settingsView, writer, NullLoggerFactory.Instance);
        host.Add(new TcuModule());
        host.StartAll();

        hub.PublishSession(new SessionInfo("lamborghini_temerario", "Lamborghini Temerario", "eifel", 10249f, 8, null));

        // 1) AC EVO reports CORSA (index 0 of 0..3 descending order) -> TCU syncs to Track
        for (var i = 0; i < 10; i++)
        {
            clock.Advance(0.02);
            hub.Publish(TelemetryFrame.Empty with
            {
                Sequence = i + 1,
                Timestamp = clock.Now,
                Status = GameStatus.Live,
                IsFresh = true,
                Gear = 2,
                Rpm = 3500f,
                MaxRpm = 10249f,
                SpeedKmh = 55f,
                Throttle = 0.20f,
                PerformanceModeName = "CORSA",
                PerformanceModeIndex = 0,
                PerformanceModeMax = 3
            });
            host.Tick();
        }

        Assert.True(diag.TryGet<TcuDiagnostics>(TcuModule.ModuleId, out var d1) && d1 is not null);
        Assert.Equal(TcuMode.Track, d1.Mode);

        // 2) Background car-profile write (like GearRatioLearner or FfbModule saving) triggers OnSettingsChanged()
        writer.SetCarValue("ffb", "recommendedGainPct", JsonValue.Create(80.0));
        clock.Advance(0.02);
        hub.Publish(TelemetryFrame.Empty with
        {
            Sequence = 100,
            Timestamp = clock.Now,
            Status = GameStatus.Live,
            IsFresh = true,
            Gear = 2,
            Rpm = 3500f,
            MaxRpm = 10249f,
            SpeedKmh = 55f,
            Throttle = 0.20f,
            PerformanceModeName = "CORSA",
            PerformanceModeIndex = 0,
            PerformanceModeMax = 3
        });
        host.Tick();

        Assert.True(diag.TryGet<TcuDiagnostics>(TcuModule.ModuleId, out var d2) && d2 is not null);
        Assert.Equal(TcuMode.Track, d2.Mode);

        // 3) Transient blank PerformanceModeName with unchanged index=0 must NOT drop Track back to Comfort
        clock.Advance(0.02);
        hub.Publish(TelemetryFrame.Empty with
        {
            Sequence = 101,
            Timestamp = clock.Now,
            Status = GameStatus.Live,
            IsFresh = true,
            Gear = 2,
            Rpm = 3500f,
            MaxRpm = 10249f,
            SpeedKmh = 55f,
            Throttle = 0.20f,
            PerformanceModeName = "",
            PerformanceModeIndex = 0,
            PerformanceModeMax = 3
        });
        host.Tick();

        Assert.True(diag.TryGet<TcuDiagnostics>(TcuModule.ModuleId, out var d3) && d3 is not null);
        Assert.Equal(TcuMode.Track, d3.Mode);

        // 4) Switching car drive mode to STRADA (index 2) cleanly switches TCU to Comfort
        clock.Advance(0.02);
        hub.Publish(TelemetryFrame.Empty with
        {
            Sequence = 102,
            Timestamp = clock.Now,
            Status = GameStatus.Live,
            IsFresh = true,
            Gear = 2,
            Rpm = 3500f,
            MaxRpm = 10249f,
            SpeedKmh = 55f,
            Throttle = 0.20f,
            PerformanceModeName = "STRADA",
            PerformanceModeIndex = 2,
            PerformanceModeMax = 3
        });
        host.Tick();

        Assert.True(diag.TryGet<TcuDiagnostics>(TcuModule.ModuleId, out var d4) && d4 is not null);
        Assert.Equal(TcuMode.Comfort, d4.Mode);
    }

    [Theory]
    // Collision-sensitive & manufacturer-specific modes across AC EVO cars
    [InlineData("ECO PRO", TcuMode.Comfort)]
    [InlineData("PTM Wet", TcuMode.Comfort)]
    [InlineData("Pioggia", TcuMode.Comfort)]
    [InlineData("Natural", TcuMode.Comfort)]
    [InlineData("All-Weather", TcuMode.Comfort)]
    [InlineData("Advanced Efficiency", TcuMode.Comfort)]
    [InlineData("Autostrada", TcuMode.Comfort)]
    [InlineData("Città", TcuMode.Comfort)]
    [InlineData("eDrive", TcuMode.Comfort)]
    [InlineData("E-Mode", TcuMode.Comfort)]
    [InlineData("GT", TcuMode.Comfort)]
    [InlineData("AWD", TcuMode.Comfort)]
    [InlineData("Individual", TcuMode.Comfort)]
    [InlineData("RS Individual", TcuMode.Comfort)]
    [InlineData("Auto", TcuMode.Comfort)]
    [InlineData("Ego", TcuMode.Comfort)]
    [InlineData("STO", TcuMode.Sport)]
    [InlineData("AWD Sport", TcuMode.Sport)]
    [InlineData("ESC Sport", TcuMode.Sport)]
    [InlineData("MDM", TcuMode.Sport)]
    [InlineData("Dynamic", TcuMode.Sport)]
    [InlineData("PERF", TcuMode.Track)]
    [InlineData("RS Perf", TcuMode.Track)]
    [InlineData("RS Performance", TcuMode.Track)]
    [InlineData("Performance", TcuMode.Track)]
    [InlineData("RS Torque Rear", TcuMode.Track)]
    [InlineData("Trofeo", TcuMode.Track)]
    [InlineData("CORSA ESC OFF", TcuMode.Track)]
    [InlineData("DSC Off", TcuMode.Track)]
    [InlineData("PSM Off", TcuMode.Track)]
    [InlineData("ESP Off", TcuMode.Track)]
    [InlineData("CST Off", TcuMode.Track)]
    [InlineData("N Custom", TcuMode.Track)]
    [InlineData("Qualifying", TcuMode.Track)]
    [InlineData("Sport+", TcuMode.Track)]
    [InlineData("GT+", TcuMode.Track)]
    [InlineData("+R", TcuMode.Track)]
    [InlineData("RWD", TcuMode.Track)]
    [InlineData("Master", TcuMode.Track)]
    [InlineData("Nürburgring", TcuMode.Track)]
    [InlineData("Drag Strip", TcuMode.Track)]
    public void GameDriveModeMapper_MapsManufacturerModesWithoutSubstringCollisions(string modeName, TcuMode expected)
    {
        Assert.True(GameDriveModeMapper.TryMapByName(modeName, out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("Personal")]
    [InlineData("Profile 1")]
    [InlineData("Second")]
    public void GameDriveModeMapper_TokenBoundaryPreventsFalseSubstringMatches(string unknownName)
    {
        Assert.False(GameDriveModeMapper.TryMapByName(unknownName, out _));
    }

    private sealed class CallbackWriter(Action<string, string, JsonNode?> onWrite) : ISettingsWriter
    {
        public void SetCarValue(string section, string key, JsonNode? value) => onWrite(section, key, value);
    }
}
