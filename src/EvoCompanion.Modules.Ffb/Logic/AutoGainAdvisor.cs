using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Ffb.Logic;

public sealed class AutoGainAdvisor : IFfbHelper
{
    private double _lastEvalTime = double.NegativeInfinity;
    private GainRecommendation? _latest;

    public string Name => "AutoGainAdvisor";
    public GainRecommendation? Latest => _latest;

    public void OnSample(in HighRateSample sample)
    {
        // Advisor operates on aggregated RobustHistogram snapshots at Tick cadence.
    }

    public void OnTick(in TickContext tick)
    {
        // Evaluation is invoked via TryEvaluate when histogram data is available.
    }

    public bool TryEvaluate(
        double now,
        RobustHistogram histogram,
        long rejectedGated,
        long rejectedImpact,
        long rejectedSpike,
        float currentGainPct,
        FfbSettings settings,
        out GainRecommendation? recommendation)
    {
        recommendation = null;
        if (histogram.AcceptedSeconds < settings.MinAcceptedSeconds || histogram.SampleCount == 0)
        {
            return false;
        }

        if (!double.IsNegativeInfinity(_lastEvalTime) &&
            now - _lastEvalTime < settings.EvaluateIntervalSeconds)
        {
            return false;
        }

        _lastEvalTime = now;
        var p99 = histogram.Percentile(0.99);
        var clipFrac = histogram.ClipFraction(settings.ClipThreshold);

        var rec = Evaluate(
            p99,
            clipFrac,
            histogram.AcceptedSeconds,
            histogram.SampleCount,
            rejectedGated,
            rejectedImpact,
            rejectedSpike,
            currentGainPct,
            settings);

        _latest = rec;
        recommendation = rec;
        return true;
    }

    public static GainRecommendation Evaluate(
        float p99,
        float clipFrac,
        double acceptedSeconds,
        long acceptedSamples,
        long rejectedGated,
        long rejectedImpact,
        long rejectedSpike,
        float currentGainPct,
        FfbSettings settings)
    {
        var total = acceptedSamples + rejectedGated + rejectedImpact + rejectedSpike;
        var gatedShare = total > 0 ? (float)rejectedGated / total : 0.0f;
        var impactShare = total > 0 ? (float)rejectedImpact / total : 0.0f;
        var spikeShare = total > 0 ? (float)rejectedSpike / total : 0.0f;
        var rejectedShare = Math.Clamp(gatedShare + impactShare + spikeShare, 0.0f, 1.0f);

        var timeFactor = (float)Math.Clamp(acceptedSeconds / 180.0, 0.0, 1.0);
        var confidence = Math.Clamp(timeFactor * (1.0f - rejectedShare), 0.0f, 1.0f);

        float multiplier;
        float recommendedGain;

        if (settings.SignalIsPostGain)
        {
            if (clipFrac > settings.ClipMaxFrac)
            {
                multiplier = Math.Clamp(1.0f - 4.0f * clipFrac, 0.80f, 0.97f);
            }
            else if (p99 < settings.P99LowTarget)
            {
                multiplier = p99 > 0.01f
                    ? Math.Clamp(settings.P99Target / p99, 1.00f, 1.25f)
                    : 1.25f;
            }
            else
            {
                multiplier = 1.0f;
            }

            recommendedGain = Math.Clamp(currentGainPct * multiplier, settings.GainMinPct, settings.GainMaxPct);
        }
        else
        {
            // Pre-gain (unsaturated raw signal): direct solution in percent
            var rawGainPct = p99 > 0.01f
                ? 100.0f * (settings.P99Target / p99)
                : settings.GainMaxPct;
            recommendedGain = Math.Clamp(rawGainPct, settings.GainMinPct, settings.GainMaxPct);
            multiplier = currentGainPct > 0.01f ? recommendedGain / currentGainPct : 1.0f;
        }

        return new GainRecommendation(
            currentGainPct,
            recommendedGain,
            multiplier,
            confidence,
            acceptedSeconds,
            gatedShare,
            impactShare,
            spikeShare);
    }

    public object Snapshot() => _latest ?? new GainRecommendation(100f, 100f, 1f, 0f, 0.0, 0f, 0f, 0f);

    public void Reset()
    {
        _lastEvalTime = double.NegativeInfinity;
        _latest = null;
    }
}
