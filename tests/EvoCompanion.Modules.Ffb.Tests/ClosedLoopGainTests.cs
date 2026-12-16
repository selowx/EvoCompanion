using System.Text.Json;
using System.Text.Json.Nodes;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Timing;
using EvoCompanion.Modules.Ffb.Logic;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvoCompanion.Modules.Ffb.Tests;

public sealed class ClosedLoopGainTests
{
    [Fact]
    public void PostGainLoop_TrueP99Of130At100Pct_ConvergesWithin6CyclesWithoutOvershootingBelow080()
    {
        // Mock game in post-gain mode:
        // Raw unsaturated signal follows |sin| distribution scaled so P99 = 1.30 at gain = 100%.
        // In-game saturated output: finalFF = min(1.0, raw * (gameGainPct / 100)).
        var gameGainPct = 100.0f;
        var settings = new FfbSettings
        {
            SignalIsPostGain = true,
            NudgerEnabled = true,
            CurrentGainPct = 100.0f,
            StepPctPerPress = 1.0f,
            MaxPressesPerApply = 5,
            NudgeSpacingMs = 150,
            MaxSessionChangePct = 30.0f
        };

        var settingsJson = JsonSerializer.SerializeToNode(settings) as JsonObject ?? new JsonObject();
        var root = new JsonObject { [FfbModule.ModuleId] = settingsJson };
        var settingsView = new LayeredSettingsView(() => root, () => null);
        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diagHub = new DiagnosticsHub(clock);
        var writer = new RecordingSettingsWriter();

        var sink = new LoopbackFfbSink(delta => gameGainPct = Math.Clamp(gameGainPct + delta, 20f, 150f));
        var host = new ModuleHost(
            clock,
            hub,
            _ => sink,
            diagHub,
            settingsView,
            writer,
            NullLoggerFactory.Instance);
        host.Add(new FfbModule());
        host.StartAll();

        long seq = 0;
        const double tickDt = 0.05; // 20 Hz ticks with 5 physics substeps = 100 Hz samples
        const int substeps = 5;
        const double subDt = tickDt / substeps;

        var cycles = 0;
        var converged = false;
        var minObservedP99 = float.MaxValue;

        // Up to 6 advisor+nudger cycles
        for (var cycle = 0; cycle < 6; cycle++)
        {
            // Drive 140 seconds of clean laps so advisor gets >= 120s (confidence >= 0.67) and >= 2 consistent evaluations
            for (var step = 0; step < (int)(140.0 / tickDt); step++)
            {
                for (var sub = 0; sub < substeps; sub++)
                {
                    var sampleT = clock.Now + sub * subDt;
                    // Smooth deterministic wave whose 99th percentile amplitude is 1.30 at 100% gain
                    // For |sin(x)|, P99(|sin(x)|) = sin(0.99 * pi/2) = 0.99988, so amplitude 1.3002 -> P99 = 1.30
                    var raw = 1.3002f * MathF.Sin((float)(sampleT * 0.9));
                    var postGain = Math.Clamp(raw * (gameGainPct / 100.0f), -1.0f, 1.0f);
                    var hr = new HighRateSample(sampleT, ++seq, postGain, LatG: 0.6f, LongG: 0.1f, VertG: 0.0f, SpeedKmh: 120f, Brake: 0f);
                    hub.PushHighRate(in hr);
                }

                clock.Advance(tickDt);
                hub.Publish(TelemetryFrame.Empty with
                {
                    Sequence = seq,
                    Timestamp = clock.Now,
                    Status = GameStatus.Live,
                    IsFresh = true,
                    InPit = false,
                    SpeedKmh = 120f,
                    LatG = 0.6f
                });
                host.Tick();
            }

            Assert.True(diagHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var prePitDiag) && prePitDiag is not null);
            var cycleP99 = prePitDiag.P99;
            var cycleClip = prePitDiag.FilteredClipFrac;
            if (cycleP99 < minObservedP99)
            {
                minObservedP99 = cycleP99;
            }

            // Never overshoots below 0.80
            Assert.True(cycleP99 >= 0.80f, $"Cycle {cycle}: P99 overshot below 0.80 ({cycleP99:F3}) at gain {gameGainPct:F1}%.");

            if (cycleP99 >= 0.88f && cycleP99 <= 0.95f && cycleClip <= 0.005f)
            {
                converged = true;
                break;
            }

            // Enter pits for 2 seconds so GainNudger executes its safe-moment batch (up to 5 presses @ 150 ms)
            var gainBeforePit = gameGainPct;
            for (var step = 0; step < (int)(2.0 / tickDt); step++)
            {
                clock.Advance(tickDt);
                hub.Publish(TelemetryFrame.Empty with
                {
                    Sequence = ++seq,
                    Timestamp = clock.Now,
                    Status = GameStatus.Live,
                    IsFresh = true,
                    InPit = true,
                    SpeedKmh = 0f
                });
                host.Tick();
            }

            if (MathF.Abs(gameGainPct - gainBeforePit) > 0.01f)
            {
                cycles++;
            }
        }

        // One final measurement lap after the 6th nudge to verify convergence if the 6th pit nudge finished it
        if (!converged)
        {
            for (var step = 0; step < (int)(120.0 / tickDt); step++)
            {
                for (var sub = 0; sub < substeps; sub++)
                {
                    var sampleT = clock.Now + sub * subDt;
                    var raw = 1.3002f * MathF.Sin((float)(sampleT * 0.9));
                    var postGain = Math.Clamp(raw * (gameGainPct / 100.0f), -1.0f, 1.0f);
                    var hr = new HighRateSample(sampleT, ++seq, postGain, LatG: 0.6f, LongG: 0.1f, VertG: 0.0f, SpeedKmh: 120f, Brake: 0f);
                    hub.PushHighRate(in hr);
                }

                clock.Advance(tickDt);
                hub.Publish(TelemetryFrame.Empty with
                {
                    Sequence = seq,
                    Timestamp = clock.Now,
                    Status = GameStatus.Live,
                    IsFresh = true,
                    InPit = false,
                    SpeedKmh = 120f,
                    LatG = 0.6f
                });
                host.Tick();
            }

            Assert.True(diagHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var finalDiag) && finalDiag is not null);
            Assert.InRange(finalDiag.P99, 0.88f, 0.95f);
            Assert.True(finalDiag.FilteredClipFrac <= 0.005f, $"Expected clipFrac <= 0.5%, got {finalDiag.FilteredClipFrac:P2}");
            converged = true;
        }

        Assert.True(converged, $"Did not converge within 6 cycles (final gameGain={gameGainPct:F1}%).");
        Assert.True(cycles <= 6);
        Assert.True(minObservedP99 >= 0.80f);
        Assert.True(writer.Values.ContainsKey("currentGainPct"));
        Assert.True(writer.Values.ContainsKey("updatedUtc"));
    }

    [Fact]
    public void FfbModule_AutoSyncCarFfbMultiplier_TracksLiveGainAndResetsHistogramOnManualChange()
    {
        var settings = new FfbSettings { AutoSyncCarFfbGain = true, CurrentGainPct = 100.0f };
        var settingsJson = JsonSerializer.SerializeToNode(settings) as JsonObject ?? new JsonObject();
        var root = new JsonObject { [FfbModule.ModuleId] = settingsJson };
        var settingsView = new LayeredSettingsView(() => root, () => null);
        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diagHub = new DiagnosticsHub(clock);
        var host = new ModuleHost(
            clock,
            hub,
            _ => new LoopbackFfbSink(_ => { }),
            diagHub,
            settingsView,
            new RecordingSettingsWriter(),
            NullLoggerFactory.Instance);
        host.Add(new FfbModule());
        host.StartAll();

        // First live frames report CarFfbMultiplier = 0.75 (75%) and feed samples into histogram
        long seq = 0;
        for (var i = 0; i < 40; i++)
        {
            var t = i * 0.05;
            clock.Set(t);
            for (var sub = 0; sub < 5; sub++)
            {
                var hr = new HighRateSample(t + sub * 0.01, ++seq, 0.60f, LatG: 0.7f, LongG: 0f, VertG: 0f, SpeedKmh: 100f, Brake: 0f);
                hub.PushHighRate(in hr);
            }

            hub.Publish(TelemetryFrame.Empty with
            {
                Sequence = seq,
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                SpeedKmh = 100f,
                LatG = 0.7f,
                CarFfbMultiplier = 0.75f
            });
            host.Tick();
        }

        Assert.True(diagHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var diag1) && diag1 is not null);
        Assert.Equal(75.0f, diag1.CurrentGainPct, 2);
        Assert.True(diag1.AcceptedSamples > 0);

        // User changes in-game gain to 60% (0.60) -> CurrentGainPct updates and histogram resets
        clock.Advance(0.05);
        hub.Publish(TelemetryFrame.Empty with
        {
            Sequence = ++seq,
            Timestamp = clock.Now,
            Status = GameStatus.Live,
            IsFresh = true,
            SpeedKmh = 100f,
            LatG = 0.7f,
            CarFfbMultiplier = 0.60f
        });
        host.Tick();

        Assert.True(diagHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var diag2) && diag2 is not null);
        Assert.Equal(60.0f, diag2.CurrentGainPct, 2);
        Assert.Equal(0, diag2.AcceptedSamples);
    }

    [Fact]
    public void FfbModule_ManualCurrentGainSettingsEdit_UpdatesDiagnosticsAndClearsStaleRecommendation()
    {
        var settings = new FfbSettings { AutoSyncCarFfbGain = false, CurrentGainPct = 100.0f, MinAcceptedSeconds = 5.0 };
        var root = new JsonObject
        {
            [FfbModule.ModuleId] = SettingsLayering.ToJsonObject(settings)
        };
        var settingsView = new LayeredSettingsView(() => root, () => null);
        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diagHub = new DiagnosticsHub(clock);
        var host = new ModuleHost(
            clock,
            hub,
            _ => new LoopbackFfbSink(_ => { }),
            diagHub,
            settingsView,
            new RecordingSettingsWriter(),
            NullLoggerFactory.Instance);
        host.Add(new FfbModule());
        host.StartAll();

        // Feed enough clean driving to generate a recommendation at 100%
        long seq = 0;
        for (var i = 0; i < 160; i++)
        {
            var t = i * 0.05;
            clock.Set(t);
            for (var sub = 0; sub < 5; sub++)
            {
                var hr = new HighRateSample(t + sub * 0.01, ++seq, 0.55f, LatG: 0.8f, LongG: 0f, VertG: 0f, SpeedKmh: 110f, Brake: 0f);
                hub.PushHighRate(in hr);
            }

            hub.Publish(TelemetryFrame.Empty with
            {
                Sequence = seq,
                Timestamp = t,
                Status = GameStatus.Live,
                IsFresh = true,
                SpeedKmh = 110f,
                LatG = 0.8f
            });
            host.Tick();
        }

        Assert.True(diagHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var before) && before is not null);
        Assert.Equal(100.0f, before.CurrentGainPct, 2);
        Assert.NotNull(before.Recommendation);

        // User edits CurrentGainPct to 75% in settings -> live diagnostics must update immediately and drop stale rec
        root[FfbModule.ModuleId] = SettingsLayering.ToJsonObject(settings with { CurrentGainPct = 75.0f });
        settingsView.Invalidate();
        clock.Advance(0.05);
        host.Tick();

        Assert.True(diagHub.TryGet<FfbDiagnostics>(FfbModule.ModuleId, out var after) && after is not null);
        Assert.Equal(75.0f, after.CurrentGainPct, 2);
        Assert.NotNull(after.Recommendation);
        Assert.Equal(75.0f, after.Recommendation.CurrentGainPct, 2);
    }

    private sealed class LoopbackFfbSink : IActionSink
    {
        private readonly Action<float> _onGainDelta;
        private long _nextId;

        public LoopbackFfbSink(Action<float> onGainDelta) => _onGainDelta = onGainDelta;

        public long Pulse(string id, int? ms = null)
        {
            if (id == FfbModule.GainUpActionId)
            {
                _onGainDelta(+1.0f);
            }
            else if (id == FfbModule.GainDownActionId)
            {
                _onGainDelta(-1.0f);
            }

            return ++_nextId;
        }

        public long Hold(string id) => ++_nextId;
        public long Release(string id) => ++_nextId;
        public long SetAxis(string id, float v) => ++_nextId;
        public void ReleaseAll() { }
    }

    private sealed class RecordingSettingsWriter : ISettingsWriter
    {
        public Dictionary<string, JsonNode?> Values { get; } = new(StringComparer.Ordinal);

        public void SetCarValue(string section, string key, JsonNode? value)
        {
            Values[key] = value;
        }
    }
}
