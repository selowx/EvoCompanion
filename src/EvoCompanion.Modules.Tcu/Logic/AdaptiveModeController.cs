using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Tcu.Logic;

/// <summary>
/// Real-world adaptive TCU behavior (like BMW/Audi ZF8): temporarily steps up
/// Comfort -> Sport -> Track under spirited driving and relaxes smoothly when cruising calmly.
/// </summary>
public sealed class AdaptiveModeController
{
    private const double SportTriggerDwellSec = 1.2;
    private const double TrackTriggerDwellSec = 2.8;

    private int _boostSteps;
    private double _sportTriggerDwell;
    private double _trackTriggerDwell;
    private double _calmDwell;

    public bool IsBoosted => _boostSteps > 0;

    public TcuMode Evaluate(TcuMode baseMode, in TelemetryFrame frame, TcuSettings settings, double dt)
    {
        if (!settings.AdaptiveModeEnabled || frame.Status != GameStatus.Live || !frame.IsFresh || frame.InPit)
        {
            Reset();
            return baseMode;
        }

        var safeDt = Math.Max(0.0, dt);
        var absLat = MathF.Abs(frame.LatG);
        var moving = frame.SpeedKmh >= 20.0f;

        // Trigger on both pedal demand AND actual forward/lateral/braking G so 840 hp hypercars
        // (accelerating at 0.65 g on 50% throttle) respond just as naturally as 245 hp hot hatches.
        var spirited = moving && (frame.Throttle >= 0.80f || frame.LongG >= 0.55f || absLat >= 0.55f || frame.LongG <= -0.65f);
        var intense = moving && ((frame.Throttle >= 0.90f && absLat >= 0.75f) || frame.LongG >= 0.85f || absLat >= 0.90f || frame.LongG <= -0.90f);
        var calm = frame.Throttle < 0.45f && frame.LongG < 0.35f && absLat < 0.30f && frame.LongG > -0.35f;

        var maxBoost = (int)TcuMode.Track - (int)baseMode;
        if (maxBoost <= 0)
        {
            _boostSteps = 0;
            return baseMode;
        }

        if (spirited)
        {
            _calmDwell = 0.0;
            _sportTriggerDwell += safeDt;
            if (_boostSteps < 1 && _sportTriggerDwell >= SportTriggerDwellSec)
            {
                _boostSteps = 1;
                _sportTriggerDwell = 0.0;
            }
        }
        else
        {
            _sportTriggerDwell = Math.Max(0.0, _sportTriggerDwell - safeDt * 0.5);
        }

        if (intense && _boostSteps < maxBoost)
        {
            _calmDwell = 0.0;
            _trackTriggerDwell += safeDt;
            if (_trackTriggerDwell >= TrackTriggerDwellSec)
            {
                _boostSteps = Math.Min(maxBoost, _boostSteps + 1);
                _trackTriggerDwell = 0.0;
            }
        }
        else
        {
            _trackTriggerDwell = Math.Max(0.0, _trackTriggerDwell - safeDt * 0.5);
        }

        if (_boostSteps > 0 && calm)
        {
            _calmDwell += safeDt;
            var relaxSec = Math.Max(3.0, settings.AdaptiveRelaxSeconds);
            if (_calmDwell >= relaxSec)
            {
                _boostSteps--;
                _calmDwell = 0.0;
            }
        }
        else if (!calm)
        {
            _calmDwell = 0.0;
        }

        _boostSteps = Math.Clamp(_boostSteps, 0, maxBoost);
        return (TcuMode)((int)baseMode + _boostSteps);
    }

    public void Reset()
    {
        _boostSteps = 0;
        _sportTriggerDwell = 0.0;
        _trackTriggerDwell = 0.0;
        _calmDwell = 0.0;
    }
}
