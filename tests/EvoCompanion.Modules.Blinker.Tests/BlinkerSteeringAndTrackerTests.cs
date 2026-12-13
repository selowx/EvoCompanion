using EvoCompanion.Core.Input;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Blinker.Logic;
using Xunit;

namespace EvoCompanion.Modules.Blinker.Tests;

public sealed class BlinkerSteeringAndTrackerTests
{
    [Fact]
    public void ComputeThresholds_Lock540_ScalesTo30And10Point8()
    {
        var settings = new BlinkerSettings { ArmDeg = 50.0f, ReturnDeg = 18.0f, ScaleWithLock = true };

        SteeringAngleProvider.ComputeThresholds(settings, 540.0f, out var thetaArm, out var thetaRet);

        Assert.Equal(30.0f, thetaArm, 3);
        Assert.Equal(10.8f, thetaRet, 3);
    }

    [Fact]
    public void ComputeThresholds_ExtremeSmallLockAndHighReturn_AppliesClamps()
    {
        var settings = new BlinkerSettings
        {
            ArmDeg = 50.0f,
            ReturnDeg = 48.0f,
            ScaleWithLock = true
        };

        // 50 * 270 / 900 = 15 -> clamped to 20; 48 * 270 / 900 = 14.4 -> clamped to 20 - 10 = 10
        SteeringAngleProvider.ComputeThresholds(settings, 270.0f, out var thetaArm, out var thetaRet);

        Assert.Equal(20.0f, thetaArm, 3);
        Assert.Equal(10.0f, thetaRet, 3);
    }

    [Fact]
    public void Resolve_NoTelemetryOrHardwareSource_ReportsUnavailable()
    {
        var frame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, SteerDegrees = null };
        var session = new SessionInfo("car", "Car", "track", 8000f, 6, SteerLockDeg: null);
        var inputs = new InputStateStore();
        var settings = new BlinkerSettings { SteerSource = SteerSourceMode.Auto, SteerLockDeg = null };

        var reading = SteeringAngleProvider.Resolve(frame, session, inputs, settings);

        Assert.False(reading.Available);
        Assert.False(string.IsNullOrEmpty(reading.UnavailableReason));
    }

    [Fact]
    public void Resolve_HardwareFallback_UsesAxisAndWheelRotation()
    {
        var frame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, SteerDegrees = null };
        var session = new SessionInfo("car", "Car", "track", 8000f, 6, SteerLockDeg: null);
        var inputs = new InputStateStore();
        inputs.SetAxis(SteeringAngleProvider.SteerAxisInputId, 0.5f);
        var settings = new BlinkerSettings { SteerSource = SteerSourceMode.Auto, WheelRotationDeg = 900.0f };

        var reading = SteeringAngleProvider.Resolve(frame, session, inputs, settings);

        Assert.True(reading.Available);
        Assert.Equal(225.0f, reading.AngleDeg, 3);
    }

    [Fact]
    public void IndicatorTracker_ShadowToggleTableAndHazardRules_MatchesSpec()
    {
        var tracker = new IndicatorTracker();
        var settings = new BlinkerSettings { TrackingSource = TrackingSourceMode.Shadow, HazardBlocksLR = true };
        var frame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, Indicators = null };

        // Off -> Left -> Off
        tracker.Update([Press(IndicatorTracker.LeftInputId, 0.10)], frame, settings);
        Assert.Equal(IndicatorState.Left, tracker.TrackedState);
        Assert.Equal(ResolvedTrackingSource.Shadow, tracker.ActiveSource);

        tracker.Update([Press(IndicatorTracker.LeftInputId, 0.20)], frame, settings);
        Assert.Equal(IndicatorState.Off, tracker.TrackedState);

        // Off -> Right -> Left -> Right -> Off
        tracker.Update([Press(IndicatorTracker.RightInputId, 0.30)], frame, settings);
        Assert.Equal(IndicatorState.Right, tracker.TrackedState);

        tracker.Update([Press(IndicatorTracker.LeftInputId, 0.40)], frame, settings);
        Assert.Equal(IndicatorState.Left, tracker.TrackedState);

        tracker.Update([Press(IndicatorTracker.RightInputId, 0.50)], frame, settings);
        Assert.Equal(IndicatorState.Right, tracker.TrackedState);

        tracker.Update([Press(IndicatorTracker.RightInputId, 0.60)], frame, settings);
        Assert.Equal(IndicatorState.Off, tracker.TrackedState);

        // Left -> Hazard; Hazard blocks L/R when HazardBlocksLR = true; Hazard -> Off
        tracker.Update([Press(IndicatorTracker.LeftInputId, 0.70)], frame, settings);
        tracker.Update([Press(IndicatorTracker.HazardInputId, 0.80)], frame, settings);
        Assert.Equal(IndicatorState.Hazard, tracker.TrackedState);

        tracker.Update([Press(IndicatorTracker.LeftInputId, 0.90)], frame, settings);
        Assert.Equal(IndicatorState.Hazard, tracker.TrackedState);

        tracker.Update([Press(IndicatorTracker.RightInputId, 1.00)], frame, settings);
        Assert.Equal(IndicatorState.Hazard, tracker.TrackedState);

        tracker.Update([Press(IndicatorTracker.HazardInputId, 1.10)], frame, settings);
        Assert.Equal(IndicatorState.Off, tracker.TrackedState);

        // Resync forces Off
        tracker.Update([Press(IndicatorTracker.LeftInputId, 1.20)], frame, settings);
        Assert.Equal(IndicatorState.Left, tracker.TrackedState);
        tracker.Update([Press(IndicatorTracker.ResyncInputId, 1.21)], frame, settings);
        Assert.Equal(IndicatorState.Off, tracker.TrackedState);

        // Debounce ignores rapid double-press within 50 ms
        tracker.Update([Press(IndicatorTracker.RightInputId, 1.30)], frame, settings);
        Assert.Equal(IndicatorState.Right, tracker.TrackedState);
        tracker.Update([Press(IndicatorTracker.RightInputId, 1.32)], frame, settings);
        Assert.Equal(IndicatorState.Right, tracker.TrackedState);
    }

    private static LogicalInputEvent Press(string id, double time) =>
        new(id, LogicalInputEventType.Pressed, 1.0f, time);
}
