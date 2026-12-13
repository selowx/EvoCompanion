using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Util;

namespace EvoCompanion.Modules.Tcu.Logic;

public sealed class SignalConditioner
{
    private const double LoadTau = 0.15;
    private const double ThrottleDotWindow = 0.10;
    private const double RpmDotWindow = 0.05;

    private readonly Ema _loadEma = new(LoadTau);
    private readonly TimedSeries _throttleHistory = new(0.25, 128);
    private readonly TimedSeries _loadHistory = new(0.25, 128);
    private readonly TimedSeries _rpmHistory = new(0.15, 128);

    private bool _cornering;

    public ConditionedSignals Update(in TelemetryFrame frame, double time, double dt)
    {
        var load = (float)_loadEma.Update(frame.Throttle, dt);
        _throttleHistory.Add(time, frame.Throttle);
        _loadHistory.Add(time, load);
        _rpmHistory.Add(time, frame.Rpm);

        var tPrev = _throttleHistory.TryGetValueAt(time - ThrottleDotWindow, out var tAgo)
            ? tAgo
            : frame.Throttle;
        var throttleDot = (frame.Throttle - tPrev) / (float)ThrottleDotWindow;

        var loadPrev = _loadHistory.TryGetValueAt(time - ThrottleDotWindow, out var lAgo)
            ? lAgo
            : load;

        var rpmPrev = _rpmHistory.TryGetValueAt(time - RpmDotWindow, out var rAgo)
            ? rAgo
            : frame.Rpm;
        var rpmDot = (frame.Rpm - rpmPrev) / (float)RpmDotWindow;

        var steerAbsDeg = frame.SteerDegrees.HasValue
            ? Math.Abs(frame.SteerDegrees.Value)
            : Math.Abs(frame.SteerNormalized) * 450f;
        var latGAbs = Math.Abs(frame.LatG);

        if (!_cornering)
        {
            if (frame.SpeedKmh > 30f && (latGAbs >= 0.35f || steerAbsDeg >= 25f))
            {
                _cornering = true;
            }
        }
        else
        {
            if (frame.SpeedKmh <= 30f || (latGAbs < 0.25f && steerAbsDeg < 18f))
            {
                _cornering = false;
            }
        }

        var braking = frame.Brake >= 0.10f;

        return new ConditionedSignals(
            Load: load,
            Load010Ago: loadPrev,
            ThrottleDot: throttleDot,
            Throttle010Ago: tPrev,
            RpmDot: rpmDot,
            Cornering: _cornering,
            Braking: braking,
            SteerAbsDeg: steerAbsDeg);
    }

    public void Reset()
    {
        _loadEma.Reset();
        _throttleHistory.Clear();
        _loadHistory.Clear();
        _rpmHistory.Clear();
        _cornering = false;
    }
}
