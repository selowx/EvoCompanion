using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Timing;
using EvoCompanion.Modules.Ffb.Logic;
using EvoCompanion.Telemetry.Mock;
using EvoCompanion.Telemetry.Mock.Recording;
using EvoCompanion.Telemetry.Mock.Scenarios;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvoCompanion.Modules.Ffb.Tests;

public sealed class FfbScenarioAndTraceTests
{
    [Fact]
    public void FfbSpikeScenario_FilteredP99Within002OfSpikeFreeGroundTruth()
    {
        // 1. Run FfbSpikeScenario (with impacts every 15s and 6ms kerb spikes every 4s) through FfbModule
        // Note: MockDrivetrain outputs VertG = 1.0 + VertGBonus; configure VertGBaseline = 1.0f for MockDrivetrain
        var settings = new FfbSettings { VertGBaseline = 1.0f };
        var spikedSource = new MockTelemetrySource(new FfbSpikeScenario());
        var spikedHub = new TelemetryHub();
        var clock = new ManualClock(0.0);
        var diagHub = new DiagnosticsHub(clock);

        var settingsJson = JsonSerializer.SerializeToNode(settings) as JsonObject ?? new JsonObject();
        var root = new JsonObject { [FfbModule.ModuleId] = settingsJson };
        var settingsView = new LayeredSettingsView(() => root, () => null);
        var ffbModule = new FfbModule();
        var host = new ModuleHost(
            clock,
            spikedHub,
            _ => new DummySink(),
            diagHub,
            settingsView,
            new DummyWriter(),
            NullLoggerFactory.Instance);
        host.Add(ffbModule);
        host.StartAll();

        // Also record unfiltered histogram on the spiked run AND a spike-free ground truth run
        var unfilteredHist = new RobustHistogram();
        var groundTruthHist = new RobustHistogram();
        var cleanSource = new MockTelemetrySource(new CleanBaselineScenario());
        var cleanHub = new TelemetryHub();

        const double moduleDt = 1.0 / 60.0;
        const int physicsSubsteps = 5; // 300 Hz physics
        const double physicsDt = moduleDt / physicsSubsteps;
        const int totalSteps = 60 * 60; // 60 seconds

        for (var step = 0; step < totalSteps; step++)
        {
            for (var sub = 0; sub < physicsSubsteps; sub++)
            {
                var spikedFrame = spikedSource.Step(physicsDt, spikedHub);
                if (spikedFrame.SpeedKmh >= settings.MinSpeedKmh)
                {
                    unfilteredHist.Add(MathF.Abs(spikedFrame.FinalFf), physicsDt, settings.HistogramHalfLifeSec);
                }

                var cleanFrame = cleanSource.Step(physicsDt, cleanHub);
                if (cleanFrame.SpeedKmh >= settings.MinSpeedKmh)
                {
                    groundTruthHist.Add(MathF.Abs(cleanFrame.FinalFf), physicsDt, settings.HistogramHalfLifeSec);
                }
            }

            clock.Advance(moduleDt);
            host.Tick();
        }

        Assert.True(diagHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var diag) && diag is not null);

        var groundTruthP99 = groundTruthHist.Percentile(0.99);
        var unfilteredClipFrac = unfilteredHist.ClipFraction(settings.ClipThreshold);
        var unfilteredP997 = unfilteredHist.Percentile(0.997);
        var filteredP99 = diag.P99;

        Assert.True(diag.ImpactCount > 0, "Expected impacts to be detected in FfbSpikeScenario.");
        Assert.True(diag.RejectedImpact > 0, "Expected impact samples to be excluded.");
        Assert.True(diag.RejectedSpike > 0, "Expected isolated kerb spikes to be rejected by Hampel filter.");
        Assert.True(unfilteredP997 > groundTruthP99 + 0.50f,
            $"Expected unfiltered P99.7 ({unfilteredP997:F3}) to be clearly higher than ground truth ({groundTruthP99:F3}).");
        Assert.True(unfilteredClipFrac > 0.003f, $"Expected unfiltered clipFrac ({unfilteredClipFrac:F4}) > 0.3%.");
        Assert.Equal(0.0f, diag.FilteredClipFrac, 4);
        Assert.InRange(Math.Abs(filteredP99 - groundTruthP99), 0.0f, 0.02f);
    }

    [Fact]
    public void DenseSpikesAndImpacts_UnfilteredP99IsMuchHigherWhileFilteredP99MatchesGroundTruth()
    {
        // Inject 1.5% impacts + kerb spikes so unfiltered P99 itself jumps to saturation while filtered P99 stays within ±0.02
        var settings = new FfbSettings { VertGBaseline = 1.0f };
        var spikedSource = new MockTelemetrySource(new DenseSpikeScenario());
        var spikedHub = new TelemetryHub();
        var clock = new ManualClock(0.0);
        var diagHub = new DiagnosticsHub(clock);

        var settingsJson = JsonSerializer.SerializeToNode(settings) as JsonObject ?? new JsonObject();
        var root = new JsonObject { [FfbModule.ModuleId] = settingsJson };
        var settingsView = new LayeredSettingsView(() => root, () => null);
        var host = new ModuleHost(
            clock,
            spikedHub,
            _ => new DummySink(),
            diagHub,
            settingsView,
            new DummyWriter(),
            NullLoggerFactory.Instance);
        host.Add(new FfbModule());
        host.StartAll();

        var unfilteredHist = new RobustHistogram();
        var groundTruthHist = new RobustHistogram();
        var cleanSource = new MockTelemetrySource(new CleanBaselineScenario());
        var cleanHub = new TelemetryHub();

        const double moduleDt = 1.0 / 60.0;
        const int physicsSubsteps = 5;
        const double physicsDt = moduleDt / physicsSubsteps;
        const int totalSteps = 60 * 40;

        for (var step = 0; step < totalSteps; step++)
        {
            for (var sub = 0; sub < physicsSubsteps; sub++)
            {
                var spikedFrame = spikedSource.Step(physicsDt, spikedHub);
                if (spikedFrame.SpeedKmh >= settings.MinSpeedKmh)
                {
                    unfilteredHist.Add(MathF.Abs(spikedFrame.FinalFf), physicsDt, settings.HistogramHalfLifeSec);
                }

                var cleanFrame = cleanSource.Step(physicsDt, cleanHub);
                if (cleanFrame.SpeedKmh >= settings.MinSpeedKmh)
                {
                    groundTruthHist.Add(MathF.Abs(cleanFrame.FinalFf), physicsDt, settings.HistogramHalfLifeSec);
                }
            }

            clock.Advance(moduleDt);
            host.Tick();
        }

        Assert.True(diagHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var diag) && diag is not null);

        var groundTruthP99 = groundTruthHist.Percentile(0.99);
        var unfilteredP99 = unfilteredHist.Percentile(0.99);
        var filteredP99 = diag.P99;

        Assert.True(unfilteredP99 > groundTruthP99 + 0.50f,
            $"Expected unfiltered P99 ({unfilteredP99:F3}) to be clearly higher than ground truth ({groundTruthP99:F3}).");
        Assert.InRange(Math.Abs(filteredP99 - groundTruthP99), 0.0f, 0.02f);
    }

    [Fact]
    public void CrashKerbsTrace_IfPresent_DetectsAndExcludesImpacts()
    {
        var tracePath = FindTraceFile("crash_kerbs.jsonl");
        if (tracePath is null)
        {
            // Optional real-game trace not recorded yet; skip cleanly per M14 spec.
            return;
        }

        var (session, frames) = ReplayTelemetrySource.LoadTrace(tracePath);
        var hub = new TelemetryHub();
        hub.PublishSession(session);
        var clock = new ManualClock(0.0);
        var diagHub = new DiagnosticsHub(clock);
        var settingsView = new LayeredSettingsView(() => new JsonObject(), () => null);
        var host = new ModuleHost(
            clock,
            hub,
            _ => new DummySink(),
            diagHub,
            settingsView,
            new DummyWriter(),
            NullLoggerFactory.Instance);
        host.Add(new FfbModule());
        host.StartAll();

        foreach (var frame in frames)
        {
            if (frame.Timestamp > clock.Now)
            {
                clock.Set(frame.Timestamp);
            }

            var hr = new HighRateSample(
                frame.Timestamp,
                frame.Sequence,
                frame.FinalFf,
                frame.LatG,
                frame.LongG,
                frame.VertG,
                frame.SpeedKmh,
                frame.Brake);
            hub.PushHighRate(in hr);
            hub.Publish(frame);
            host.Tick();
        }

        Assert.True(diagHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var diag) && diag is not null);
        Assert.True(diag.ImpactCount > 0);
        Assert.True(diag.RejectedImpact > 0);
    }

    private static string? FindTraceFile(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "TestData", "traces", fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    private sealed class CleanBaselineScenario : IScenario
    {
        public string Name => "ffb_clean_baseline";

        public ScenarioInput Evaluate(double timeSeconds, in TelemetryFrame lastFrame)
        {
            var throttle = lastFrame.SpeedKmh < 120f ? 0.65f : 0.30f;
            var baseCurve = 0.008f * MathF.Sin((float)(timeSeconds * 0.6));
            return new ScenarioInput(Throttle: throttle, Curvature: baseCurve);
        }
    }

    private sealed class DenseSpikeScenario : IScenario
    {
        public string Name => "ffb_dense_spike";

        public ScenarioInput Evaluate(double timeSeconds, in TelemetryFrame lastFrame)
        {
            var throttle = lastFrame.SpeedKmh < 120f ? 0.65f : 0.30f;
            var baseCurve = 0.008f * MathF.Sin((float)(timeSeconds * 0.6));

            var ffbSpike = 0f;
            var latGBonus = 0f;
            var vertGBonus = 0f;

            // Impact every 8 s lasting 120 ms (~1.5% of samples) + kerb spike every 2 s lasting 6 ms
            if (timeSeconds >= 4.0 && (timeSeconds % 8.0) < 0.12)
            {
                latGBonus = 4.2f;
                vertGBonus = 3.1f;
                ffbSpike = 1.0f;
            }
            else if (timeSeconds >= 2.0 && (timeSeconds % 2.0) < 0.006)
            {
                ffbSpike = 0.95f;
            }

            return new ScenarioInput(
                Throttle: throttle,
                Curvature: baseCurve,
                FfbSpike: ffbSpike,
                LatGBonus: latGBonus,
                VertGBonus: vertGBonus);
        }
    }

    private sealed class DummySink : IActionSink
    {
        private long _id;
        public long Pulse(string id, int? ms = null) => ++_id;
        public long Hold(string id) => ++_id;
        public long Release(string id) => ++_id;
        public long SetAxis(string id, float v) => ++_id;
        public void ReleaseAll() { }
    }

    private sealed class DummyWriter : ISettingsWriter
    {
        public void SetCarValue(string section, string key, JsonNode? value) { }
    }
}
