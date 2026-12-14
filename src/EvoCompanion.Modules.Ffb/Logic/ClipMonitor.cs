using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Ffb.Logic;

public sealed class ClipMonitor : IFfbHelper
{
    private const double InstantWindowSec = 0.050;
    private const double PeakHoldSec = 1.5;
    private const double PeakDecayPerSec = 0.5;
    private const double ClipWindowSec = 5.0;

    private readonly Queue<(double Time, float Amp)> _instantWindow = new(64);
    private readonly Queue<(double Time, bool Clipped)> _clipWindow = new(4096);

    private float _ffbScale = 1.0f;
    private float _clipThreshold = 0.95f;

    private float _instant;
    private float _peakBase;
    private double _peakHoldTime = double.NegativeInfinity;
    private float _peakHold;
    private int _windowClippedCount;
    private long _sessionTotal;
    private long _sessionClipped;

    public string Name => "ClipMonitor";
    public float Instant => _instant;
    public float PeakHold => _peakHold;
    public float ClipFrac5s => _clipWindow.Count > 0 ? (float)_windowClippedCount / _clipWindow.Count : 0.0f;
    public float ClipFracSession => _sessionTotal > 0 ? (float)_sessionClipped / _sessionTotal : 0.0f;
    public long TotalSamples => _sessionTotal;
    public long ClippedSamples => _sessionClipped;

    public void Configure(float ffbScale, float clipThreshold)
    {
        _ffbScale = ffbScale;
        _clipThreshold = clipThreshold;
    }

    public void OnSample(in HighRateSample sample)
    {
        if (!float.IsFinite(sample.FinalFf))
        {
            return;
        }

        var t = sample.Timestamp;
        var a = MathF.Abs(sample.FinalFf) * _ffbScale;

        // 50 ms instant max window
        _instantWindow.Enqueue((t, a));
        EvictInstant(t);

        // Peak hold: hold 1.5 s then decay at 0.5 / s
        var decayed = ComputeDecayedPeak(t);
        if (a >= decayed && a > 0.0f)
        {
            _peakBase = a;
            _peakHoldTime = t;
            _peakHold = a;
        }
        else
        {
            _peakHold = decayed;
        }

        // Clipping fractions (5 s window + session): gate on moving speed (>= 5 km/h) so stationary pit time
        // does not dilute session clip percentages, while Instant and PeakHold remain live at all speeds.
        if (float.IsFinite(sample.SpeedKmh) && sample.SpeedKmh >= 5.0f)
        {
            var clipped = a >= _clipThreshold;
            _sessionTotal++;
            if (clipped)
            {
                _sessionClipped++;
                _windowClippedCount++;
            }

            _clipWindow.Enqueue((t, clipped));
        }

        EvictClipWindow(t);
    }

    public void OnTick(in TickContext tick)
    {
        var t = tick.Time;
        EvictInstant(t);
        EvictClipWindow(t);
        _peakHold = ComputeDecayedPeak(t);
    }

    public ClipMonitorSnapshot GetSnapshot() => new(
        _instant,
        _peakHold,
        ClipFrac5s,
        ClipFracSession,
        _sessionTotal,
        _sessionClipped);

    public object Snapshot() => GetSnapshot();

    public void Reset()
    {
        _instantWindow.Clear();
        _clipWindow.Clear();
        _instant = 0.0f;
        _peakBase = 0.0f;
        _peakHoldTime = double.NegativeInfinity;
        _peakHold = 0.0f;
        _windowClippedCount = 0;
        _sessionTotal = 0;
        _sessionClipped = 0;
    }

    private float ComputeDecayedPeak(double now)
    {
        if (double.IsNegativeInfinity(_peakHoldTime))
        {
            return 0.0f;
        }

        var elapsedAfterHold = now - (_peakHoldTime + PeakHoldSec);
        if (elapsedAfterHold <= 0.0)
        {
            return _peakBase;
        }

        var decayed = _peakBase - (float)(elapsedAfterHold * PeakDecayPerSec);
        return decayed > 0.0f ? decayed : 0.0f;
    }

    private void EvictInstant(double now)
    {
        var cutoff = now - InstantWindowSec;
        while (_instantWindow.Count > 0 && _instantWindow.Peek().Time < cutoff)
        {
            _instantWindow.Dequeue();
        }

        var max = 0.0f;
        foreach (var item in _instantWindow)
        {
            if (item.Amp > max)
            {
                max = item.Amp;
            }
        }

        _instant = max;
    }

    private void EvictClipWindow(double now)
    {
        var cutoff = now - ClipWindowSec;
        while (_clipWindow.Count > 0 && _clipWindow.Peek().Time < cutoff)
        {
            if (_clipWindow.Dequeue().Clipped)
            {
                _windowClippedCount--;
            }
        }
    }
}
