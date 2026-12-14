using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Ffb.Logic;
using Xunit;

namespace EvoCompanion.Modules.Ffb.Tests;

public sealed class ClipMonitorTests
{
    [Fact]
    public void SyntheticStream_ComputesExactClipFractionInstantAndPeakHoldDecay()
    {
        var mon = new ClipMonitor();
        mon.Configure(ffbScale: 1.0f, clipThreshold: 0.95f);

        // 10 samples at 10 ms spacing: 2 samples >= 0.95 -> exact clipFrac = 0.20
        for (var i = 0; i < 10; i++)
        {
            var ff = i is 2 or 7 ? 0.98f : 0.40f;
            var s = new HighRateSample(i * 0.01, i + 1, ff, 0f, 0f, 0f, 100f, 0f);
            mon.OnSample(in s);
        }

        Assert.Equal(0.20f, mon.ClipFracSession, 4);
        Assert.Equal(0.20f, mon.ClipFrac5s, 4);
        Assert.Equal(0.98f, mon.PeakHold, 4);
        // Sample 7 was at t=0.07, latest sample 9 is at t=0.09 (within 50 ms window) -> instant = 0.98
        Assert.Equal(0.98f, mon.Instant, 4);

        // At t=0.13, sample 7 (t=0.07, 0.98) has expired (>50 ms), sample 9 (t=0.09, 0.40) is still in window -> instant = 0.40
        var low1 = new HighRateSample(0.13, 11, 0.30f, 0f, 0f, 0f, 100f, 0f);
        mon.OnSample(in low1);
        Assert.Equal(0.40f, mon.Instant, 4);

        // At t=0.15, sample 9 (t=0.09) has also expired (>50 ms) -> instant drops to 0.30
        var low2 = new HighRateSample(0.15, 12, 0.30f, 0f, 0f, 0f, 100f, 0f);
        mon.OnSample(in low2);
        Assert.Equal(0.30f, mon.Instant, 4);

        // Peak hold stays at 0.98 for 1.5 s after t=0.07 (i.e. up to t=1.57)
        var tickAt150 = new TickContext { Time = 1.50 };
        mon.OnTick(in tickAt150);
        Assert.Equal(0.98f, mon.PeakHold, 4);

        // At t = 2.07 (0.5 s past 1.57) -> decayed by 0.5 * 0.5 = 0.25 -> 0.73
        var tickAt207 = new TickContext { Time = 2.07 };
        mon.OnTick(in tickAt207);
        Assert.Equal(0.73f, mon.PeakHold, 3);
    }

    [Fact]
    public void SampleGate_CountsEveryRejectionReason()
    {
        var gate = new SampleGate();
        var settings = new FfbSettings { MinSpeedKmh = 20.0f };
        var liveFrame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, InPit = false };
        var goodSample = new HighRateSample(1.0, 1, 0.5f, 0f, 0f, 0f, 80f, 0f);

        Assert.Equal(SampleGateReason.NotLive, gate.Evaluate(liveFrame with { Status = GameStatus.Paused }, in goodSample, settings));
        Assert.Equal(SampleGateReason.Stale, gate.Evaluate(liveFrame with { IsFresh = false }, in goodSample, settings));
        Assert.Equal(SampleGateReason.InPit, gate.Evaluate(liveFrame with { InPit = true }, in goodSample, settings));
        Assert.Equal(SampleGateReason.LowSpeed, gate.Evaluate(liveFrame, goodSample with { SpeedKmh = 10f }, settings));
        Assert.Equal(SampleGateReason.InvalidValue, gate.Evaluate(liveFrame, goodSample with { FinalFf = float.NaN }, settings));
        Assert.Equal(SampleGateReason.Accepted, gate.Evaluate(liveFrame, in goodSample, settings));

        Assert.Equal(1, gate.NotLiveCount);
        Assert.Equal(1, gate.StaleCount);
        Assert.Equal(1, gate.InPitCount);
        Assert.Equal(1, gate.LowSpeedCount);
        Assert.Equal(1, gate.InvalidValueCount);
        Assert.Equal(5, gate.TotalRejected);
        Assert.Equal(1, gate.AcceptedCount);
    }

    [Fact]
    public void SampleGate_ActiveLoadGate_RejectsStraightLineLowLoadAndAcceptsCorneringOrLoadedFfb()
    {
        var gate = new SampleGate();
        var settings = new FfbSettings { ActiveLoadGateEnabled = true, MinActiveLatG = 0.25f, MinActiveFfb = 0.12f };
        var liveFrame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, InPit = false };

        var straightUnloaded = new HighRateSample(1.0, 1, FinalFf: 0.05f, LatG: 0.04f, LongG: 0.2f, VertG: 0f, SpeedKmh: 220f, Brake: 0f);
        Assert.Equal(SampleGateReason.LowLoad, gate.Evaluate(liveFrame, in straightUnloaded, settings));
        Assert.Equal(1, gate.LowLoadCount);

        var loadedCorner = straightUnloaded with { Timestamp = 1.01, Sequence = 2, LatG = 0.45f, FinalFf = 0.08f };
        Assert.Equal(SampleGateReason.Accepted, gate.Evaluate(liveFrame, in loadedCorner, settings));

        var loadedFfb = straightUnloaded with { Timestamp = 1.02, Sequence = 3, LatG = 0.05f, FinalFf = 0.20f };
        Assert.Equal(SampleGateReason.Accepted, gate.Evaluate(liveFrame, in loadedFfb, settings));
    }

    [Fact]
    public void ClipMonitor_StationaryPitTime_DoesNotDiluteSessionClipFraction()
    {
        var mon = new ClipMonitor();
        mon.Configure(ffbScale: 1.0f, clipThreshold: 0.95f);

        // 10 driving samples at 100 km/h: 2 clipped -> 20%
        for (var i = 0; i < 10; i++)
        {
            var s = new HighRateSample(i * 0.01, i + 1, i is 0 or 5 ? 0.98f : 0.40f, 0f, 0f, 0f, SpeedKmh: 100f, Brake: 0f);
            mon.OnSample(in s);
        }

        // 100 stationary samples at 0 km/h -> live Instant responds, but Session clip % stays 20%
        for (var i = 0; i < 100; i++)
        {
            var s = new HighRateSample(0.20 + i * 0.01, 20 + i, 0.15f, 0f, 0f, 0f, SpeedKmh: 0f, Brake: 0f);
            mon.OnSample(in s);
        }

        Assert.Equal(0.20f, mon.ClipFracSession, 4);
        Assert.Equal(0.15f, mon.Instant, 4);
    }
}
