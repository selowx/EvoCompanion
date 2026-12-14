using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Ffb.Logic;

public sealed class GainNudger
{
    private const float ConsistencyTolerancePct = 2.0f;
    private const float MinConfidence = 0.6f;
    private const double StraightLineHoldSec = 1.0;

    private float _currentGainPct = 100.0f;
    private float _sessionCumulativeDeltaPct;
    private GainRecommendation? _previousRec;
    private GainRecommendation? _latestRec;
    private bool _hasTwoConsistent;

    private int _remainingPresses;
    private int _pressDirection;
    private double _nextPressTime = double.NegativeInfinity;
    private double? _straightLineSince;

    public NudgerState State { get; private set; } = NudgerState.Disabled;
    public float CurrentGainPct => _currentGainPct;
    public float SessionCumulativeDeltaPct => _sessionCumulativeDeltaPct;

    public void InitializeGain(float gainPct)
    {
        _currentGainPct = gainPct;
        _sessionCumulativeDeltaPct = 0.0f;
        _previousRec = null;
        _latestRec = null;
        _hasTwoConsistent = false;
        _remainingPresses = 0;
        _pressDirection = 0;
        _nextPressTime = double.NegativeInfinity;
        _straightLineSince = null;
    }

    public void SyncExternalGain(float gainPct)
    {
        _currentGainPct = gainPct;
    }

    public void OnActionDropped(float droppedStepDeltaPct, FfbSettings settings)
    {
        _currentGainPct = Math.Clamp(_currentGainPct - droppedStepDeltaPct, settings.GainMinPct, settings.GainMaxPct);
        _sessionCumulativeDeltaPct -= droppedStepDeltaPct;
        _remainingPresses = 0;
        _pressDirection = 0;
        State = settings.NudgerEnabled ? NudgerState.Idle : NudgerState.Disabled;
    }

    public void OnRecommendation(GainRecommendation rec)
    {
        if (_latestRec is not null &&
            MathF.Abs(rec.RecommendedGainPct - _latestRec.RecommendedGainPct) <= ConsistencyTolerancePct)
        {
            _hasTwoConsistent = true;
        }
        else
        {
            _hasTwoConsistent = false;
        }

        _previousRec = _latestRec;
        _latestRec = rec;
    }

    public NudgerStepResult Step(
        double now,
        in TelemetryFrame frame,
        float instantFfb,
        bool applyNowPressed,
        FfbSettings settings)
    {
        if (!settings.NudgerEnabled)
        {
            _remainingPresses = 0;
            _pressDirection = 0;
            _straightLineSince = null;
            State = NudgerState.Disabled;
            return new NudgerStepResult(0, false, _currentGainPct);
        }

        // Continue active nudge batch (150 ms spacing)
        if (_remainingPresses > 0)
        {
            State = NudgerState.Nudging;
            if (now >= _nextPressTime)
            {
                var dir = _pressDirection;
                _remainingPresses--;
                _nextPressTime = now + settings.NudgeSpacingMs / 1000.0;

                var stepDelta = dir * settings.StepPctPerPress;
                _currentGainPct = Math.Clamp(_currentGainPct + stepDelta, settings.GainMinPct, settings.GainMaxPct);
                _sessionCumulativeDeltaPct += stepDelta;

                var completed = _remainingPresses == 0;
                if (completed)
                {
                    _pressDirection = 0;
                    _previousRec = null;
                    _latestRec = null;
                    _hasTwoConsistent = false;
                    State = NudgerState.Idle;
                }

                return new NudgerStepResult(dir, completed, _currentGainPct);
            }

            return new NudgerStepResult(0, false, _currentGainPct);
        }

        // Update optional straight-line safety dwell
        if (settings.StraightLineNudgeEnabled &&
            frame.Status == GameStatus.Live &&
            MathF.Abs(frame.LatG) < 0.2f &&
            instantFfb < 0.3f)
        {
            _straightLineSince ??= now;
        }
        else
        {
            _straightLineSince = null;
        }

        if (_latestRec is null || !_hasTwoConsistent || _latestRec.Confidence < MinConfidence)
        {
            State = NudgerState.Idle;
            return new NudgerStepResult(0, false, _currentGainPct);
        }

        // Compute allowed target respecting floors/ceilings and ±30% session cap
        var targetClamped = Math.Clamp(_latestRec.RecommendedGainPct, settings.GainMinPct, settings.GainMaxPct);
        var desiredDelta = targetClamped - _currentGainPct;

        var maxPosAllowed = settings.MaxSessionChangePct - _sessionCumulativeDeltaPct;
        var maxNegAllowed = -settings.MaxSessionChangePct - _sessionCumulativeDeltaPct;
        var cappedDelta = Math.Clamp(desiredDelta, maxNegAllowed, maxPosAllowed);

        if (MathF.Abs(desiredDelta) >= settings.StepPctPerPress &&
            MathF.Abs(cappedDelta) < settings.StepPctPerPress)
        {
            State = NudgerState.SessionCapReached;
            return new NudgerStepResult(0, false, _currentGainPct);
        }

        if (MathF.Abs(cappedDelta) < settings.StepPctPerPress)
        {
            State = NudgerState.Idle;
            return new NudgerStepResult(0, false, _currentGainPct);
        }

        var isSafeMoment =
            applyNowPressed ||
            frame.InPit ||
            frame.SpeedKmh < 5.0f ||
            (_straightLineSince.HasValue && now - _straightLineSince.Value >= StraightLineHoldSec);

        if (!isSafeMoment)
        {
            State = NudgerState.PendingSafeMoment;
            return new NudgerStepResult(0, false, _currentGainPct);
        }

        var presses = (int)MathF.Floor(MathF.Abs(cappedDelta) / settings.StepPctPerPress);
        presses = Math.Clamp(presses, 0, settings.MaxPressesPerApply);
        if (presses <= 0)
        {
            State = NudgerState.Idle;
            return new NudgerStepResult(0, false, _currentGainPct);
        }

        _pressDirection = cappedDelta > 0.0f ? 1 : -1;
        _remainingPresses = presses;
        _nextPressTime = now;

        // Emit first press immediately on this tick
        return Step(now, in frame, instantFfb, applyNowPressed: false, settings);
    }

    public void Reset()
    {
        _sessionCumulativeDeltaPct = 0.0f;
        _previousRec = null;
        _latestRec = null;
        _hasTwoConsistent = false;
        _remainingPresses = 0;
        _pressDirection = 0;
        _nextPressTime = double.NegativeInfinity;
        _straightLineSince = null;
        State = NudgerState.Disabled;
    }
}
