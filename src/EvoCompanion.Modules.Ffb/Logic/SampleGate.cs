using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Ffb.Logic;

public sealed class SampleGate
{
    public long AcceptedCount { get; private set; }
    public long NotLiveCount { get; private set; }
    public long StaleCount { get; private set; }
    public long InPitCount { get; private set; }
    public long LowSpeedCount { get; private set; }
    public long InvalidValueCount { get; private set; }
    public long LowLoadCount { get; private set; }

    public long TotalRejected => NotLiveCount + StaleCount + InPitCount + LowSpeedCount + InvalidValueCount + LowLoadCount;

    public SampleGateReason Evaluate(in TelemetryFrame frame, in HighRateSample sample, FfbSettings settings)
    {
        if (frame.Status != GameStatus.Live)
        {
            NotLiveCount++;
            return SampleGateReason.NotLive;
        }

        if (!frame.IsFresh)
        {
            StaleCount++;
            return SampleGateReason.Stale;
        }

        if (frame.InPit)
        {
            InPitCount++;
            return SampleGateReason.InPit;
        }

        if (!float.IsFinite(sample.SpeedKmh) || sample.SpeedKmh < settings.MinSpeedKmh)
        {
            LowSpeedCount++;
            return SampleGateReason.LowSpeed;
        }

        if (!float.IsFinite(sample.FinalFf))
        {
            InvalidValueCount++;
            return SampleGateReason.InvalidValue;
        }

        if (settings.ActiveLoadGateEnabled &&
            MathF.Abs(sample.LatG) < settings.MinActiveLatG &&
            MathF.Abs(sample.FinalFf) * settings.FfbScale < settings.MinActiveFfb)
        {
            LowLoadCount++;
            return SampleGateReason.LowLoad;
        }

        AcceptedCount++;
        return SampleGateReason.Accepted;
    }

    public void Reset()
    {
        AcceptedCount = 0;
        NotLiveCount = 0;
        StaleCount = 0;
        InPitCount = 0;
        LowSpeedCount = 0;
        InvalidValueCount = 0;
        LowLoadCount = 0;
    }
}
