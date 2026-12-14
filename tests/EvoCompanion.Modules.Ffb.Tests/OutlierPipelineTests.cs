using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Ffb.Logic;
using Xunit;

namespace EvoCompanion.Modules.Ffb.Tests;

public sealed class OutlierPipelineTests
{
    [Fact]
    public void ImpactDetector_HorizontalGTrigger_FlagsAbove3Point5G()
    {
        var detector = new ImpactDetector();
        var settings = new FfbSettings();

        var normal = new HighRateSample(1.0, 1, 0.5f, LatG: 2.0f, LongG: 1.5f, VertG: 0.0f, SpeedKmh: 120f, Brake: 0f);
        Assert.Equal(ImpactTriggerKind.None, detector.Process(in normal, settings));

        var hit = new HighRateSample(1.01, 2, 1.0f, LatG: 3.0f, LongG: 2.0f, VertG: 0.0f, SpeedKmh: 120f, Brake: 0f);
        Assert.Equal(ImpactTriggerKind.HorizontalG, detector.Process(in hit, settings));
        // Consecutive 333 Hz samples within the same 50 ms hit coalesce into 1 distinct ImpactCount event
        for (var i = 1; i <= 15; i++)
        {
            var cont = new HighRateSample(1.01 + i * 0.003, 2 + i, 1.0f, LatG: 3.2f, LongG: 2.0f, VertG: 0.0f, SpeedKmh: 120f, Brake: 0f);
            detector.Process(in cont, settings);
        }

        Assert.Equal(1, detector.ImpactCount);
        Assert.True(detector.HorizontalGTriggers >= 1);
    }

    [Fact]
    public void ImpactDetector_VerticalGTrigger_RespectsConfigurableBaseline()
    {
        // AC EVO default baseline = 0.0 g (gravity removed)
        var acEvoSettings = new FfbSettings { VertGBaseline = 0.0f };
        var detectorEvo = new ImpactDetector();
        var restEvo = new HighRateSample(1.0, 1, 0.2f, 0f, 0f, VertG: 0.0f, 100f, 0f);
        Assert.Equal(ImpactTriggerKind.None, detectorEvo.Process(in restEvo, acEvoSettings));

        var kerbEvo = new HighRateSample(1.1, 2, 0.9f, 0f, 0f, VertG: 2.7f, 100f, 0f);
        Assert.Equal(ImpactTriggerKind.VerticalG, detectorEvo.Process(in kerbEvo, acEvoSettings));

        // 1.0 g baseline (e.g. gravity-included telemetry)
        var gravitySettings = new FfbSettings { VertGBaseline = 1.0f };
        var detectorGrav = new ImpactDetector();
        var mildBounce = new HighRateSample(1.0, 1, 0.3f, 0f, 0f, VertG: 3.0f, 100f, 0f); // |3.0 - 1.0| = 2.0 <= 2.5
        Assert.Equal(ImpactTriggerKind.None, detectorGrav.Process(in mildBounce, gravitySettings));

        var hardSlam = new HighRateSample(1.1, 2, 0.9f, 0f, 0f, VertG: 3.7f, 100f, 0f); // |3.7 - 1.0| = 2.7 > 2.5
        Assert.Equal(ImpactTriggerKind.VerticalG, detectorGrav.Process(in hardSlam, gravitySettings));
    }

    [Fact]
    public void ImpactDetector_JerkTrigger_FlagsAbove40GPerSecOver20ms()
    {
        var detector = new ImpactDetector();
        var settings = new FfbSettings();

        var s0 = new HighRateSample(1.000, 1, 0.3f, LatG: 0.0f, LongG: 0.0f, VertG: 0.0f, 100f, 0f);
        Assert.Equal(ImpactTriggerKind.None, detector.Process(in s0, settings));

        // Delta G = 1.0 g over 0.020 s = 50 g/s > 40 g/s (well below 3.5 g horiz and 2.5 g vert)
        var s1 = new HighRateSample(1.020, 2, 0.5f, LatG: 1.0f, LongG: 0.0f, VertG: 0.0f, 100f, 0f);
        Assert.Equal(ImpactTriggerKind.Jerk, detector.Process(in s1, settings));
        Assert.Equal(1, detector.JerkTriggers);
    }

    [Fact]
    public void ImpactDetector_UnbrakedSpeedDropTrigger_DistinguishesCrashFromHardBraking()
    {
        var detector = new ImpactDetector();
        var settings = new FfbSettings();

        // Hard braking: speed drops 30 km/h in 0.4 s with Brake = 0.9 -> NOT an impact
        var b0 = new HighRateSample(1.0, 1, 0.4f, 0f, -1.0f, 0f, SpeedKmh: 150f, Brake: 0.9f);
        var b1 = new HighRateSample(1.4, 2, 0.4f, 0f, -1.0f, 0f, SpeedKmh: 120f, Brake: 0.9f);
        Assert.Equal(ImpactTriggerKind.None, detector.Process(in b0, settings));
        Assert.Equal(ImpactTriggerKind.None, detector.Process(in b1, settings));

        // Unbraked crash: speed drops 25 km/h in 0.3 s with Brake = 0.0 -> impact!
        var c0 = new HighRateSample(2.0, 3, 0.4f, 0f, 0f, 0f, SpeedKmh: 120f, Brake: 0.0f);
        var c1 = new HighRateSample(2.3, 4, 0.9f, 0f, 0f, 0f, SpeedKmh: 95f, Brake: 0.0f);
        Assert.Equal(ImpactTriggerKind.None, detector.Process(in c0, settings));
        Assert.Equal(ImpactTriggerKind.UnbrakedSpeedDrop, detector.Process(in c1, settings));
        Assert.Equal(1, detector.SpeedDropTriggers);
    }

    [Fact]
    public void DelayedCommitBuffer_DropsPre05sAndPost20sAroundImpact()
    {
        var detector = new ImpactDetector();
        var buffer = new DelayedCommitBuffer();
        var settings = new FfbSettings { ImpactPreWindowSec = 0.5, ImpactPostWindowSec = 2.0 };
        var committedTimes = new List<double>();

        // Feed 100 Hz samples from t=0.00 to t=8.00; inject impact at t=4.00
        for (var i = 0; i <= 800; i++)
        {
            var t = i * 0.01;
            var latG = i == 400 ? 4.5f : 0.5f;
            var sample = new HighRateSample(t, i + 1, 0.5f, latG, 0f, 0f, 120f, 0f);
            detector.Process(in sample, settings);
            buffer.Push(t, 0.5f, settings.ImpactPreWindowSec, detector, (ts, _) => committedTimes.Add(ts));
        }

        // No sample in [3.50, 6.00] should have been committed
        Assert.DoesNotContain(committedTimes, ts => ts >= 3.50 - 1e-6 && ts <= 6.00 + 1e-6);
        // Samples before 3.50 and after 6.00 (up to 7.50 because of 0.5 s delay) are committed
        Assert.Contains(committedTimes, ts => ts < 3.45);
        Assert.Contains(committedTimes, ts => ts > 6.05);
        Assert.True(buffer.ImpactRejectedCount >= 250);
    }

    [Fact]
    public void HampelFilter_RemovesSingleSpikeAndKeepsSustained300msPlateau()
    {
        var hampel = new HampelFilter();
        var settings = new FfbSettings();

        // Warm up 0.5 s of steady 0.30 at 100 Hz
        for (var i = 0; i < 50; i++)
        {
            Assert.True(hampel.Process(i * 0.01, 0.30f, settings));
        }

        // Single 1-sample spike of 0.95 -> rejected
        Assert.False(hampel.Process(0.50, 0.95f, settings));
        Assert.Equal(1, hampel.SpikeRejectedCount);

        // Return to 0.30 for 0.3 s
        for (var i = 51; i < 80; i++)
        {
            Assert.True(hampel.Process(i * 0.01, 0.30f, settings));
        }

        // Sustained 300 ms plateau at 0.80 (t = 0.80 .. 1.10, 31 samples) -> majority accepted
        var plateauAccepted = 0;
        for (var i = 80; i <= 110; i++)
        {
            if (hampel.Process(i * 0.01, 0.80f, settings))
            {
                plateauAccepted++;
            }
        }

        Assert.True(plateauAccepted >= 15, $"Expected sustained 300 ms plateau to be kept, got {plateauAccepted}/31 accepted.");
    }

    [Fact]
    public void RobustHistogram_MatchesSortedReferenceWithinOneBinAndAppliesHalfLife()
    {
        var hist = new RobustHistogram();
        var rng = new Random(12345);
        var values = new float[5000];

        for (var i = 0; i < values.Length; i++)
        {
            // Bimodal-ish driving signal in [0.05, 1.05]
            var v = (float)(0.10 + 0.85 * Math.Pow(rng.NextDouble(), 1.8));
            values[i] = v;
            // Half-life disabled (dt = 0) to compare exact unweighted percentiles against sorted array
            hist.Add(v, drivingDt: 0.0, halfLifeSec: 120.0);
        }

        Array.Sort(values);
        var refP50 = values[(int)(values.Length * 0.50)];
        var refP95 = values[(int)(values.Length * 0.95)];
        var refP99 = values[(int)(values.Length * 0.99)];

        Assert.InRange(Math.Abs(hist.Percentile(0.50) - refP50), 0.0f, RobustHistogram.BinWidth);
        Assert.InRange(Math.Abs(hist.Percentile(0.95) - refP95), 0.0f, RobustHistogram.BinWidth);
        Assert.InRange(Math.Abs(hist.Percentile(0.99) - refP99), 0.0f, RobustHistogram.BinWidth);

        // Exponential forgetting half-life test:
        // Add 100 samples of 0.20, then advance 120 s (1 half-life) and add 100 samples of 0.80 ->
        // weight ratio should be 1 : 2 (so 0.80 has 2/3 of total weight, P50 is at 0.80, clip/weight matches).
        var decayHist = new RobustHistogram();
        for (var i = 0; i < 100; i++)
        {
            decayHist.Add(0.20f, drivingDt: 0.0, halfLifeSec: 120.0);
        }

        // Advance exactly 120 s (1 half-life) before adding the next batch
        decayHist.Add(0.80f, drivingDt: 120.0, halfLifeSec: 120.0);
        for (var i = 1; i < 100; i++)
        {
            decayHist.Add(0.80f, drivingDt: 0.0, halfLifeSec: 120.0);
        }

        // 100*1 weight at 0.20 vs 100*2 weight at 0.80 -> 0.20 is 33.3%, 0.80 is 66.7%
        // Therefore P30 <= 0.21 and P40 >= 0.79!
        Assert.InRange(decayHist.Percentile(0.30), 0.19f, 0.21f);
        Assert.InRange(decayHist.Percentile(0.40), 0.79f, 0.81f);
    }

    [Fact]
    public void HampelFilter_Centered_PreservesFastCornerEntryRampAndRejectsIsolatedKerbSpikes()
    {
        var hampel = new HampelFilter();
        var settings = new FfbSettings { HampelWindowSec = 0.25, HampelSigmaFactor = 5.0f, HampelMinDelta = 0.15f };
        var accepted = new List<(double Time, float Amp)>();

        // 0.00..0.49 s: steady 0.25 at 100 Hz; single 10 ms kerb spike (0.98) at t=0.25
        for (var i = 0; i < 50; i++)
        {
            var t = i * 0.01;
            var amp = i == 25 ? 0.98f : 0.25f;
            hampel.ProcessCentered(t, amp, settings, (ts, a) => accepted.Add((ts, a)));
        }

        // 0.50..0.59 s: fast 100 ms corner turn-in ramp 0.25 -> 0.85
        for (var i = 0; i < 10; i++)
        {
            var t = 0.50 + i * 0.01;
            var amp = 0.25f + 0.60f * (i + 1) / 10.0f;
            hampel.ProcessCentered(t, amp, settings, (ts, a) => accepted.Add((ts, a)));
        }

        // 0.60..1.10 s: sustained corner load at 0.85 (includes +0.125s lookahead flush)
        for (var i = 0; i <= 50; i++)
        {
            var t = 0.60 + i * 0.01;
            hampel.ProcessCentered(t, 0.85f, settings, (ts, a) => accepted.Add((ts, a)));
        }

        // Kerb spike at t=0.25 must be rejected
        Assert.DoesNotContain(accepted, x => Math.Abs(x.Time - 0.25) < 1e-4);
        Assert.Equal(1, hampel.SpikeRejectedCount);

        // Fast corner entry ramp + plateau (0.50..0.90) must be preserved with zero false spike rejections!
        var highLoadAccepted = accepted.Count(x => x.Time >= 0.55 && x.Time <= 0.90 && x.Amp >= 0.55f);
        Assert.Equal(36, highLoadAccepted);
    }
}
