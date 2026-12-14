using EvoCompanion.Core.Input;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Blinker.Logic;

public sealed class IndicatorTracker
{
    public const string LeftInputId = "blinker.left";
    public const string RightInputId = "blinker.right";
    public const string HazardInputId = "blinker.hazard";
    public const string ResyncInputId = "blinker.resync";

    private IndicatorState _shadowState = IndicatorState.Off;
    private double _lastLeftPress = double.NegativeInfinity;
    private double _lastRightPress = double.NegativeInfinity;
    private double _lastHazardPress = double.NegativeInfinity;

    public IndicatorState TrackedState { get; private set; } = IndicatorState.Off;
    public ResolvedTrackingSource ActiveSource { get; private set; } = ResolvedTrackingSource.Shadow;
    public IndicatorState ShadowState => _shadowState;

    public void Update(
        IReadOnlyList<LogicalInputEvent> inputs,
        TelemetryFrame frame,
        BlinkerSettings settings)
    {
        var acceptShadowInput = frame.Status == GameStatus.Live && frame.IsFresh;

        for (var i = 0; i < inputs.Count; i++)
        {
            var ev = inputs[i];
            if (ev.Type != LogicalInputEventType.Pressed)
            {
                continue;
            }

            if (string.Equals(ev.Id, ResyncInputId, StringComparison.Ordinal))
            {
                _shadowState = IndicatorState.Off;
            }
            else if (!acceptShadowInput)
            {
                // Ignore blinker keypresses while paused / in menus so shadow state never desyncs from the game
                continue;
            }
            else if (string.Equals(ev.Id, LeftInputId, StringComparison.Ordinal))
            {
                if (ev.Timestamp - _lastLeftPress >= settings.ShadowDebounceSec)
                {
                    _lastLeftPress = ev.Timestamp;
                    ApplyLeftToggle(settings.HazardBlocksLR);
                }
            }
            else if (string.Equals(ev.Id, RightInputId, StringComparison.Ordinal))
            {
                if (ev.Timestamp - _lastRightPress >= settings.ShadowDebounceSec)
                {
                    _lastRightPress = ev.Timestamp;
                    ApplyRightToggle(settings.HazardBlocksLR);
                }
            }
            else if (string.Equals(ev.Id, HazardInputId, StringComparison.Ordinal))
            {
                if (ev.Timestamp - _lastHazardPress >= settings.ShadowDebounceSec)
                {
                    _lastHazardPress = ev.Timestamp;
                    ApplyHazardToggle();
                }
            }
        }

        var useTelemetry = settings.TrackingSource switch
        {
            TrackingSourceMode.Telemetry => true,
            TrackingSourceMode.Shadow => false,
            _ => frame.Indicators.HasValue && frame.IsFresh
        };

        if (useTelemetry)
        {
            ActiveSource = ResolvedTrackingSource.Telemetry;
            if (frame.Indicators.HasValue)
            {
                TrackedState = frame.Indicators.Value;
                if (frame.IsFresh)
                {
                    _shadowState = frame.Indicators.Value;
                }
            }
            else
            {
                TrackedState = IndicatorState.Off;
            }
        }
        else
        {
            ActiveSource = ResolvedTrackingSource.Shadow;
            TrackedState = _shadowState;
        }
    }

    public void NotifySelfCancel(BlinkerDirection direction)
    {
        if ((direction == BlinkerDirection.Left && _shadowState == IndicatorState.Left) ||
            (direction == BlinkerDirection.Right && _shadowState == IndicatorState.Right))
        {
            _shadowState = IndicatorState.Off;
            if (ActiveSource == ResolvedTrackingSource.Shadow)
            {
                TrackedState = IndicatorState.Off;
            }
        }
    }

    public void RevertSelfCancel(BlinkerDirection direction)
    {
        if (_shadowState == IndicatorState.Off && direction != BlinkerDirection.None)
        {
            _shadowState = direction == BlinkerDirection.Left ? IndicatorState.Left : IndicatorState.Right;
            if (ActiveSource == ResolvedTrackingSource.Shadow)
            {
                TrackedState = _shadowState;
            }
        }
    }

    public void Reset()
    {
        _shadowState = IndicatorState.Off;
        TrackedState = IndicatorState.Off;
        ActiveSource = ResolvedTrackingSource.Shadow;
        _lastLeftPress = double.NegativeInfinity;
        _lastRightPress = double.NegativeInfinity;
        _lastHazardPress = double.NegativeInfinity;
    }

    private void ApplyLeftToggle(bool hazardBlocksLR)
    {
        _shadowState = _shadowState switch
        {
            IndicatorState.Off => IndicatorState.Left,
            IndicatorState.Left => IndicatorState.Off,
            IndicatorState.Right => IndicatorState.Left,
            IndicatorState.Hazard => hazardBlocksLR ? IndicatorState.Hazard : IndicatorState.Left,
            _ => IndicatorState.Off
        };
    }

    private void ApplyRightToggle(bool hazardBlocksLR)
    {
        _shadowState = _shadowState switch
        {
            IndicatorState.Off => IndicatorState.Right,
            IndicatorState.Left => IndicatorState.Right,
            IndicatorState.Right => IndicatorState.Off,
            IndicatorState.Hazard => hazardBlocksLR ? IndicatorState.Hazard : IndicatorState.Right,
            _ => IndicatorState.Off
        };
    }

    private void ApplyHazardToggle()
    {
        _shadowState = _shadowState == IndicatorState.Hazard
            ? IndicatorState.Off
            : IndicatorState.Hazard;
    }
}
