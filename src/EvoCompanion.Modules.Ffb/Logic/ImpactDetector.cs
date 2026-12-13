using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Ffb.Logic;

public sealed class ImpactDetector
{
    private const double JerkWindowSec = 0.020;
    private const double SpeedDropWindowSec = 0.500;
    private const float UnbrakedBrakeThreshold = 0.5f;

    private readonly Queue<(double Time, float LatG, float LongG, float VertG)> _gHistory = new(32);
    private readonly Queue<(double Time, float SpeedKmh)> _unbrakedSpeedHistory = new(256);
    private readonly List<(double Start, double End)> _exclusionWindows = new(16);
    private double _lastImpactEventTime = double.NegativeInfinity;

    public long ImpactCount { get; private set; }
    public long HorizontalGTriggers { get; private set; }
    public long JerkTriggers { get; private set; }
    public long VerticalGTriggers { get; private set; }
    public long SpeedDropTriggers { get; private set; }

    public ImpactTriggerKind Process(in HighRateSample sample, FfbSettings settings)
    {
        var t = sample.Timestamp;
        var trigger = ImpactTriggerKind.None;

        // 1. Horizontal G: sqrt(LatG^2 + LongG^2) > 3.5 g
        var horizG = MathF.Sqrt(sample.LatG * sample.LatG + sample.LongG * sample.LongG);
        if (horizG > settings.ImpactHorizontalGThreshold)
        {
            HorizontalGTriggers++;
            trigger = ImpactTriggerKind.HorizontalG;
        }

        // 2. Vertical G: |VertG - baseline| > 2.5 g (default baseline = 0.0 g for AC EVO)
        var vertDelta = MathF.Abs(sample.VertG - settings.VertGBaseline);
        if (vertDelta > settings.ImpactVertDeltaGThreshold)
        {
            VerticalGTriggers++;
            if (trigger == ImpactTriggerKind.None)
            {
                trigger = ImpactTriggerKind.VerticalG;
            }
        }

        // 3. Jerk: |ΔG| / Δt > 40 g/s over a 20 ms window
        while (_gHistory.Count > 0 && t - _gHistory.Peek().Time > JerkWindowSec + 0.002)
        {
            _gHistory.Dequeue();
        }

        if (_gHistory.Count > 0)
        {
            var oldest = _gHistory.Peek();
            var dt = t - oldest.Time;
            if (dt >= 0.001)
            {
                var dLat = sample.LatG - oldest.LatG;
                var dLong = sample.LongG - oldest.LongG;
                var dVert = sample.VertG - oldest.VertG;
                var deltaG = MathF.Sqrt(dLat * dLat + dLong * dLong + dVert * dVert);
                if (deltaG / (float)dt > settings.ImpactJerkThreshold)
                {
                    JerkTriggers++;
                    if (trigger == ImpactTriggerKind.None)
                    {
                        trigger = ImpactTriggerKind.Jerk;
                    }
                }
            }
        }

        _gHistory.Enqueue((t, sample.LatG, sample.LongG, sample.VertG));

        // 4. Unbraked speed drop > 20 km/h within 0.5 s while Brake < 0.5
        if (sample.Brake >= UnbrakedBrakeThreshold)
        {
            _unbrakedSpeedHistory.Clear();
        }
        else
        {
            while (_unbrakedSpeedHistory.Count > 0 && t - _unbrakedSpeedHistory.Peek().Time > SpeedDropWindowSec)
            {
                _unbrakedSpeedHistory.Dequeue();
            }

            var maxSpeed = sample.SpeedKmh;
            foreach (var entry in _unbrakedSpeedHistory)
            {
                if (entry.SpeedKmh > maxSpeed)
                {
                    maxSpeed = entry.SpeedKmh;
                }
            }

            if (maxSpeed - sample.SpeedKmh > settings.ImpactSpeedDropKmh)
            {
                SpeedDropTriggers++;
                if (trigger == ImpactTriggerKind.None)
                {
                    trigger = ImpactTriggerKind.UnbrakedSpeedDrop;
                }
            }

            _unbrakedSpeedHistory.Enqueue((t, sample.SpeedKmh));
        }

        if (trigger != ImpactTriggerKind.None)
        {
            // Count distinct impact events (coalesce consecutive 333 Hz samples within 0.5 s of the same hit)
            if (double.IsNegativeInfinity(_lastImpactEventTime) || t - _lastImpactEventTime > 0.5)
            {
                ImpactCount++;
            }

            _lastImpactEventTime = t;
            AddExclusionWindow(t - settings.ImpactPreWindowSec, t + settings.ImpactPostWindowSec, t);
        }

        return trigger;
    }

    public bool IsExcluded(double sampleTime)
    {
        for (var i = 0; i < _exclusionWindows.Count; i++)
        {
            var w = _exclusionWindows[i];
            if (sampleTime >= w.Start && sampleTime <= w.End)
            {
                return true;
            }
        }

        return false;
    }

    public void Reset()
    {
        _gHistory.Clear();
        _unbrakedSpeedHistory.Clear();
        _exclusionWindows.Clear();
        _lastImpactEventTime = double.NegativeInfinity;
        ImpactCount = 0;
        HorizontalGTriggers = 0;
        JerkTriggers = 0;
        VerticalGTriggers = 0;
        SpeedDropTriggers = 0;
    }

    private void AddExclusionWindow(double start, double end, double now)
    {
        // Prune old windows well behind current delayed commit window
        var pruneCutoff = now - 5.0;
        for (var i = _exclusionWindows.Count - 1; i >= 0; i--)
        {
            if (_exclusionWindows[i].End < pruneCutoff)
            {
                _exclusionWindows.RemoveAt(i);
            }
        }

        // Merge with last window if overlapping/adjacent
        if (_exclusionWindows.Count > 0)
        {
            var lastIdx = _exclusionWindows.Count - 1;
            var last = _exclusionWindows[lastIdx];
            if (start <= last.End)
            {
                _exclusionWindows[lastIdx] = (Math.Min(last.Start, start), Math.Max(last.End, end));
                return;
            }
        }

        _exclusionWindows.Add((start, end));
    }
}
