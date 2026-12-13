using EvoCompanion.Modules.Ffb.Logic;
using Xunit;

namespace EvoCompanion.Modules.Ffb.Tests;

public sealed class AutoGainAdvisorTests
{
    [Theory]
    // Clip-heavy: clipFrac = 0.02 -> m = 1 - 0.08 = 0.92 -> gain 92
    [InlineData(true, 100f, 0.98f, 0.02f, 0.92f, 92.0f)]
    // Extreme clip: clipFrac = 0.20 -> m clamped to 0.80 -> gain 80
    [InlineData(true, 100f, 1.00f, 0.20f, 0.80f, 80.0f)]
    // Mild clip: clipFrac = 0.006 -> m = 0.976 -> clamped to 0.97 -> gain 97
    [InlineData(true, 100f, 0.96f, 0.006f, 0.97f, 97.0f)]
    // Under-driven: P99 = 0.80, clipFrac = 0 -> m = 0.92/0.80 = 1.15 -> gain 115
    [InlineData(true, 100f, 0.80f, 0.000f, 1.15f, 115.0f)]
    // Very under-driven: P99 = 0.50 -> m clamped to 1.25 -> gain 125
    [InlineData(true, 100f, 0.50f, 0.000f, 1.25f, 125.0f)]
    // Converged: P99 = 0.91, clipFrac = 0.003 <= 0.005 -> m = 1.00 -> gain 100
    [InlineData(true, 100f, 0.91f, 0.003f, 1.00f, 100.0f)]
    // Gain floor clamp: current 22%, extreme clip -> 22 * 0.80 = 17.6 -> clamped to 20
    [InlineData(true, 22f, 1.00f, 0.20f, 0.80f, 20.0f)]
    // Gain ceiling clamp: current 130%, under-driven -> 130 * 1.25 = 162.5 -> clamped to 150
    [InlineData(true, 130f, 0.50f, 0.00f, 1.25f, 150.0f)]
    public void Evaluate_PostGainFormulasAndClamps_MatchSpec(
        bool isPostGain,
        float currentGain,
        float p99,
        float clipFrac,
        float expectedMult,
        float expectedGain)
    {
        var settings = new FfbSettings { SignalIsPostGain = isPostGain };

        var rec = AutoGainAdvisor.Evaluate(
            p99,
            clipFrac,
            acceptedSeconds: 180.0,
            acceptedSamples: 10000,
            rejectedGated: 0,
            rejectedImpact: 0,
            rejectedSpike: 0,
            currentGainPct: currentGain,
            settings);

        Assert.Equal(expectedMult, rec.Multiplier, 3);
        Assert.Equal(expectedGain, rec.RecommendedGainPct, 2);
        Assert.Equal(1.0f, rec.Confidence, 3);
    }

    [Theory]
    // Pre-gain direct solution: 100 * 0.92 / 1.15 = 80%
    [InlineData(1.15f, 80.0f)]
    // Pre-gain under-driven: 100 * 0.92 / 0.50 = 184% -> clamped to 150%
    [InlineData(0.50f, 150.0f)]
    // Pre-gain extreme raw signal: 100 * 0.92 / 6.0 = 15.3% -> clamped to 20%
    [InlineData(6.00f, 20.0f)]
    public void Evaluate_PreGainDirectSolution_MatchesSpec(float p99Raw, float expectedGain)
    {
        var settings = new FfbSettings { SignalIsPostGain = false };

        var rec = AutoGainAdvisor.Evaluate(
            p99Raw,
            clipFrac: 0f,
            acceptedSeconds: 180.0,
            acceptedSamples: 10000,
            rejectedGated: 0,
            rejectedImpact: 0,
            rejectedSpike: 0,
            currentGainPct: 100f,
            settings);

        Assert.Equal(expectedGain, rec.RecommendedGainPct, 2);
    }

    [Fact]
    public void Evaluate_ConfidenceFormula_MatchesTimeAndRejectedShare()
    {
        var settings = new FfbSettings();

        // acceptedSeconds = 90 -> timeFactor = 0.5; rejected = 2000 / 10000 = 0.2 -> confidence = 0.5 * 0.8 = 0.4
        var rec = AutoGainAdvisor.Evaluate(
            p99: 0.90f,
            clipFrac: 0.0f,
            acceptedSeconds: 90.0,
            acceptedSamples: 8000,
            rejectedGated: 500,
            rejectedImpact: 1000,
            rejectedSpike: 500,
            currentGainPct: 100f,
            settings);

        Assert.Equal(0.40f, rec.Confidence, 4);
        Assert.Equal(0.05f, rec.RejectedGatedShare, 4);
        Assert.Equal(0.10f, rec.RejectedImpactShare, 4);
        Assert.Equal(0.05f, rec.RejectedSpikeShare, 4);
    }

    [Fact]
    public void TryEvaluate_WaitsFor60SecondsThenEvaluatesEvery10Seconds()
    {
        var advisor = new AutoGainAdvisor();
        var hist = new RobustHistogram();
        var settings = new FfbSettings();

        // 50 seconds -> not ready yet
        for (var i = 0; i < 500; i++)
        {
            hist.Add(0.75f, 0.1, settings.HistogramHalfLifeSec);
        }

        Assert.False(advisor.TryEvaluate(50.0, hist, 0, 0, 0, 100f, settings, out _));

        // Add 15 more seconds -> 65 s >= 60 s -> evaluates
        for (var i = 0; i < 150; i++)
        {
            hist.Add(0.75f, 0.1, settings.HistogramHalfLifeSec);
        }

        Assert.True(advisor.TryEvaluate(65.0, hist, 0, 0, 0, 100f, settings, out var rec1));
        Assert.NotNull(rec1);

        // 5 s later -> rate limited
        Assert.False(advisor.TryEvaluate(70.0, hist, 0, 0, 0, 100f, settings, out _));

        // 10 s later -> evaluates again
        Assert.True(advisor.TryEvaluate(75.0, hist, 0, 0, 0, 100f, settings, out var rec2));
        Assert.NotNull(rec2);
    }
}
