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
        var steerNormAbs = Math.Abs(frame.SteerNormalized);
        if (steerNormAbs < 1e-4f && frame.SteerDegrees.HasValue)
        {
            steerNormAbs = Math.Min(1.0f, Math.Abs(frame.SteerDegrees.Value) / 450f);
        }

        var latGAbs = Math.Abs(frame.LatG);

        // Primary cornering hold is lateral G; steering-angle predictive lead scales with steering lock and speed
        // so gentle low-speed bends on 900 deg road cars do not hold gears prematurely.
        if (!_cornering)
        {
            var steerPredictiveEnter =
                (steerNormAbs >= 0.08f && frame.SpeedKmh > 55f) ||
                steerNormAbs >= 0.14f;
            if (frame.SpeedKmh > 30f && (latGAbs >= 0.35f || steerPredictiveEnter))
            {
                _cornering = true;
            }
        }
        else
        {
            var steerPredictiveStillActive =
                (steerNormAbs >= 0.055f && frame.SpeedKmh > 55f) ||
                steerNormAbs >= 0.10f;
            if (frame.SpeedKmh <= 30f || (latGAbs < 0.25f && !steerPredictiveStillActive))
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
