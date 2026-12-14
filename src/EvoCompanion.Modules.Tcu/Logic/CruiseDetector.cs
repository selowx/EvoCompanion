using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Tcu.Logic;

/// <summary>
/// Detects sustained steady-state highway cruising (e.g. Free Roam) to gently bias upshifts
/// into taller overdrive gears without triggering on hills, corners, or spirited driving.
/// </summary>
public sealed class CruiseDetector
{
    private const double EntryDwellSeconds = 4.0;
    private const float EnterMinSpeedKmh = 55.0f;
    private const float ExitMinSpeedKmh = 48.0f;
    private const float EnterMinThrottle = 0.05f;
    private const float EnterMaxThrottle = 0.32f;
    private const float ExitMinThrottle = 0.02f;
    private const float ExitMaxThrottle = 0.38f;
    private const float EnterMaxThrottleDot = 0.80f;
    private const float ExitMaxThrottleDot = 1.00f;
    private const float EnterMaxLatG = 0.15f;
    private const float ExitMaxLatG = 0.22f;
    private const float EnterMaxLongG = 0.12f;
    private const float ExitMaxLongG = 0.18f;
    private const float MaxUphillGrade = 0.025f;

    private double _steadyDuration;

    public bool IsCruising { get; private set; }

    public bool Update(
        TcuMode mode,
        in TelemetryFrame frame,
        in ConditionedSignals signals,
        bool slipActive,
        TcuSettings settings,
        double dt)
    {
        if (!settings.CruiseDetectionEnabled ||
            mode == TcuMode.Track ||
            frame.Status != GameStatus.Live ||
            !frame.IsFresh ||
            frame.InPit ||
            frame.Gear < 1)
        {
            Reset();
            return false;
        }

        var uphill = false;
        if (frame.PitchRad is { } pitchRad && float.IsFinite(pitchRad))
        {
            var rawGrade = Math.Clamp(MathF.Sin(pitchRad), -0.25f, 0.25f);
            var squatComp = Math.Clamp(frame.LongG * 0.025f, -0.04f, 0.04f);
            uphill = (rawGrade - squatComp) > MaxUphillGrade;
        }

        var absLat = MathF.Abs(frame.LatG);
        var absLong = MathF.Abs(frame.LongG);

        if (!IsCruising)
        {
            var steadyCruise =
                !signals.Cornering &&
                !signals.Braking &&
                !slipActive &&
                !uphill &&
                frame.SpeedKmh >= EnterMinSpeedKmh &&
                frame.Throttle >= EnterMinThrottle &&
                frame.Throttle <= EnterMaxThrottle &&
                MathF.Abs(signals.ThrottleDot) <= EnterMaxThrottleDot &&
                absLat <= EnterMaxLatG &&
                absLong <= EnterMaxLongG;

            if (steadyCruise)
            {
                _steadyDuration += Math.Max(0.0, dt);
                if (_steadyDuration >= EntryDwellSeconds)
                {
                    IsCruising = true;
                }
            }
            else
            {
                _steadyDuration = 0.0;
            }
        }
        else
        {
            var exitCruise =
                signals.Cornering ||
                signals.Braking ||
                slipActive ||
                uphill ||
                frame.SpeedKmh < ExitMinSpeedKmh ||
                frame.Throttle < ExitMinThrottle ||
                frame.Throttle > ExitMaxThrottle ||
                signals.ThrottleDot > ExitMaxThrottleDot ||
                absLat > ExitMaxLatG ||
                absLong > ExitMaxLongG;

            if (exitCruise)
            {
                Reset();
            }
        }

        return IsCruising;
    }

    public static float GetUpshiftBias(TcuMode mode, bool isCruising)
    {
        if (!isCruising)
        {
            return 0.0f;
        }

        return mode switch
        {
            TcuMode.Comfort => -0.05f,
            TcuMode.Sport => -0.03f,
            _ => 0.0f
        };
    }

    public void Reset()
    {
        _steadyDuration = 0.0;
        IsCruising = false;
    }
}
