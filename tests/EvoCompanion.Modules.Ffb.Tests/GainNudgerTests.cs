using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Ffb.Logic;
using Xunit;

namespace EvoCompanion.Modules.Ffb.Tests;

public sealed class GainNudgerTests
{
    [Fact]
    public void Step_NeverActsWhenDisabledOrDrivingAtSpeedWithoutApplyNow()
    {
        var nudger = new GainNudger();
        nudger.InitializeGain(100f);

        var rec1 = MakeRec(100f, 85f, confidence: 0.9f);
        var rec2 = MakeRec(100f, 84f, confidence: 0.9f);
        nudger.OnRecommendation(rec1);
        nudger.OnRecommendation(rec2);

        var drivingFrame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, SpeedKmh = 120f, InPit = false };

        // Disabled by default -> no emit
        var disabledSettings = new FfbSettings { NudgerEnabled = false };
        var rDisabled = nudger.Step(10.0, in drivingFrame, 0.5f, applyNowPressed: true, disabledSettings);
        Assert.Equal(0, rDisabled.EmitDirection);
        Assert.Equal(NudgerState.Disabled, nudger.State);

        // Enabled, driving at 120 km/h, not in pit, no apply_now -> PendingSafeMoment, no emit
        var enabledSettings = new FfbSettings { NudgerEnabled = true };
        var rDriving = nudger.Step(10.1, in drivingFrame, 0.5f, applyNowPressed: false, enabledSettings);
        Assert.Equal(0, rDriving.EmitDirection);
        Assert.Equal(NudgerState.PendingSafeMoment, nudger.State);

        // apply_now pressed -> emits immediately even at speed
        var rApplyNow = nudger.Step(10.2, in drivingFrame, 0.5f, applyNowPressed: true, enabledSettings);
        Assert.Equal(-1, rApplyNow.EmitDirection);
    }

    [Fact]
    public void Step_RequiresTwoConsistentRecsWithin2PctAndConfidenceAtLeast06()
    {
        var nudger = new GainNudger();
        nudger.InitializeGain(100f);
        var settings = new FfbSettings { NudgerEnabled = true };
        var pitFrame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, SpeedKmh = 0f, InPit = true };

        // Single rec -> does not act
        nudger.OnRecommendation(MakeRec(100f, 85f, confidence: 0.9f));
        Assert.Equal(0, nudger.Step(1.0, in pitFrame, 0f, false, settings).EmitDirection);

        // Second rec diverges by > 2% (85 -> 90) -> not consistent -> does not act
        nudger.OnRecommendation(MakeRec(100f, 90f, confidence: 0.9f));
        Assert.Equal(0, nudger.Step(1.1, in pitFrame, 0f, false, settings).EmitDirection);

        // Third rec within 2% (90 -> 89) but low confidence (0.5 < 0.6) -> does not act
        nudger.OnRecommendation(MakeRec(100f, 89f, confidence: 0.5f));
        Assert.Equal(0, nudger.Step(1.2, in pitFrame, 0f, false, settings).EmitDirection);

        // Fourth rec within 2% (89 -> 88.5) AND confidence 0.7 >= 0.6 -> acts!
        nudger.OnRecommendation(MakeRec(100f, 88.5f, confidence: 0.7f));
        Assert.Equal(-1, nudger.Step(1.3, in pitFrame, 0f, false, settings).EmitDirection);
    }

    [Fact]
    public void Step_RespectsMax5Presses150msSpacingSessionCapAndFloorCeiling()
    {
        var nudger = new GainNudger();
        nudger.InitializeGain(100f);
        var settings = new FfbSettings
        {
            NudgerEnabled = true,
            StepPctPerPress = 1.0f,
            MaxPressesPerApply = 5,
            NudgeSpacingMs = 150,
            MaxSessionChangePct = 30.0f,
            GainMinPct = 20.0f,
            GainMaxPct = 150.0f
        };
        var pitFrame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, SpeedKmh = 0f, InPit = true };

        // Apply 6 batches of -5% = -30% cumulative session change (each batch capped at 5 presses, spaced 150 ms)
        var t = 0.0;
        for (var batch = 0; batch < 6; batch++)
        {
            nudger.OnRecommendation(MakeRec(nudger.CurrentGainPct, 40f, confidence: 0.95f));
            nudger.OnRecommendation(MakeRec(nudger.CurrentGainPct, 40f, confidence: 0.95f));

            var emits = 0;
            var lastEmitT = double.NegativeInfinity;
            var completed = false;
            for (var step = 0; step < 30 && !completed; step++)
            {
                t += 0.05;
                var res = nudger.Step(t, in pitFrame, 0f, false, settings);
                if (res.EmitDirection != 0)
                {
                    if (!double.IsNegativeInfinity(lastEmitT))
                    {
                        Assert.True(t - lastEmitT >= 0.149, $"Spacing violated: {t - lastEmitT:F3}s");
                    }

                    lastEmitT = t;
                    emits++;
                }

                completed = res.CompletedBatch;
            }

            Assert.Equal(5, emits);
            Assert.True(completed);
        }

        Assert.Equal(70.0f, nudger.CurrentGainPct, 2);
        Assert.Equal(-30.0f, nudger.SessionCumulativeDeltaPct, 2);

        // 7th batch wanting to go even lower -> blocked by ±30% session cap!
        nudger.OnRecommendation(MakeRec(70f, 40f, confidence: 0.95f));
        nudger.OnRecommendation(MakeRec(70f, 40f, confidence: 0.95f));
        var cappedRes = nudger.Step(t + 1.0, in pitFrame, 0f, false, settings);
        Assert.Equal(0, cappedRes.EmitDirection);
        Assert.Equal(NudgerState.SessionCapReached, nudger.State);

        // Floor / ceiling enforcement test
        var floorNudger = new GainNudger();
        floorNudger.InitializeGain(22f);
        floorNudger.OnRecommendation(MakeRec(22f, 10f, confidence: 0.95f));
        floorNudger.OnRecommendation(MakeRec(22f, 10f, confidence: 0.95f));
        var floorEmits = 0;
        for (var i = 0; i < 20; i++)
        {
            var r = floorNudger.Step(i * 0.2, in pitFrame, 0f, false, settings);
            if (r.EmitDirection != 0)
            {
                floorEmits++;
            }
        }

        Assert.Equal(2, floorEmits);
        Assert.Equal(20.0f, floorNudger.CurrentGainPct, 2);
    }

    [Fact]
    public void OnActionDropped_RollsBackGainAndAbortsActiveBatch()
    {
        var nudger = new GainNudger();
        var settings = new FfbSettings { NudgerEnabled = true, StepPctPerPress = 1.0f };
        nudger.InitializeGain(100f);

        nudger.OnRecommendation(MakeRec(100f, 95f, 0.85f));
        nudger.OnRecommendation(MakeRec(100f, 95f, 0.85f));

        var pitFrame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, InPit = true, SpeedKmh = 0f };
        var r1 = nudger.Step(10.0, in pitFrame, 0.0f, applyNowPressed: false, settings);
        Assert.Equal(-1, r1.EmitDirection);
        Assert.Equal(99f, nudger.CurrentGainPct, 2);

        // Dispatcher dropped the pulse (e.g. Unbound / KillSwitch) -> rolls back to 100% and cancels remaining presses
        nudger.OnActionDropped(-1.0f, settings);
        Assert.Equal(100f, nudger.CurrentGainPct, 2);
        Assert.Equal(0f, nudger.SessionCumulativeDeltaPct, 2);
        Assert.Equal(NudgerState.Idle, nudger.State);
    }

    private static GainRecommendation MakeRec(float cur, float rec, float confidence) =>
        new(cur, rec, rec / cur, confidence, 180.0, 0f, 0f, 0f);
}
