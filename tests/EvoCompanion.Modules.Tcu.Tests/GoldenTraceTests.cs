using System.IO;
using EvoCompanion.Modules.Tcu.Logic;
using EvoCompanion.Telemetry.Mock.Recording;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class GoldenTraceTests
{
    [Fact]
    public void RecordedTraces_OpenLoopPlanner_HasNoMidCornerUpshiftsOrRapidOppositeDecisions()
    {
        var tracesDir = FindTracesDir();
        if (tracesDir is null || !Directory.Exists(tracesDir))
        {
            return; // Skip cleanly when no local traces exist
        }

        var files = Directory.GetFiles(tracesDir, "*.jsonl");
        if (files.Length == 0)
        {
            return;
        }

        foreach (var file in files)
        {
            var (session, frames) = ReplayTelemetrySource.LoadTrace(file);
            var settings = new TcuSettings { Mode = TcuMode.Sport };
            var profile = settings.GetProfile(TcuMode.Sport);
            var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
            var conditioner = new SignalConditioner();
            var learner = new GearRatioLearner();
            learner.SetSessionMaxGear(session.MaxGear);
            var slip = new SlipDetector();
            var holds = new DrivingHolds();
            var kickdown = new KickdownDetector();
            var planner = new ShiftPlanner();

            var decisions = new List<(double Time, ShiftDecision Decision, float LatG)>();
            var lastShift = -10.0;
            var lastUp = -10.0;
            double? prevTime = null;

            for (var i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                var dt = prevTime.HasValue ? Math.Max(0.0, f.Timestamp - prevTime.Value) : 0.01;
                prevTime = f.Timestamp;

                if (f.Status != Core.Telemetry.GameStatus.Live || !f.IsFresh || f.InPit || f.Gear <= 0)
                {
                    continue;
                }

                var sig = conditioner.Update(in f, f.Timestamp, dt);
                var slipActive = slip.Update(in f, in sig, learner, settings, dt);
                learner.Update(in f, sig.RpmDot, slipActive, f.Timestamp, dt);
                var holdFlags = holds.Update(in f, in sig, profile, slipActive, slip.IsDriftHold, f.Timestamp, dt);
                var kdSteps = kickdown.Evaluate(in f, in sig, profile, settings, learner, f.Timestamp, lastShift);

                var dec = planner.Evaluate(new PlannerInput
                {
                    Time = f.Timestamp,
                    Dt = dt,
                    Frame = f,
                    Signals = sig,
                    Settings = settings,
                    Profile = profile,
                    Curves = curves,
                    Learner = learner,
                    LastShiftTime = lastShift,
                    LastUpshiftTime = lastUp,
                    MaxGear = learner.MaxGear,
                    Holds = holdFlags,
                    SlipActive = slipActive,
                    DriftHold = slip.IsDriftHold,
                    KickdownSteps = kdSteps,
                    Selector = TcuSelector.S,
                    RearLocking = SlipDetector.IsRearLocking(in f, settings)
                });

                if (dec.Kind != ShiftDecisionKind.None)
                {
                    decisions.Add((f.Timestamp, dec, f.LatG));
                    lastShift = f.Timestamp;
                    if (dec.Kind == ShiftDecisionKind.Up)
                    {
                        lastUp = f.Timestamp;
                    }
                }
            }

            foreach (var d in decisions)
            {
                if (d.Decision.Kind == ShiftDecisionKind.Up && Math.Abs(d.LatG) >= 0.35f)
                {
                    Assert.Equal(ShiftDecisionReason.LimiterGuard, d.Decision.Reason);
                }
            }

            for (var i = 1; i < decisions.Count; i++)
            {
                var prev = decisions[i - 1];
                var cur = decisions[i];
                if (prev.Decision.Kind != cur.Decision.Kind)
                {
                    Assert.True(cur.Time - prev.Time >= 1.0,
                        $"Trace '{Path.GetFileName(file)}': opposite shift pair within 1.0s ({prev.Decision.Kind} @ {prev.Time:F2}s -> {cur.Decision.Kind} @ {cur.Time:F2}s).");
                }
            }
        }
    }

    private static string? FindTracesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "EvoCompanion.sln")))
            {
                return Path.Combine(dir.FullName, "tests", "TestData", "traces");
            }

            dir = dir.Parent;
        }

        return null;
    }
}
