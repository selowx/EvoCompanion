using EvoCompanion.Core.Input;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Blinker.Logic;
using Xunit;

namespace EvoCompanion.Modules.Blinker.Tests;

public sealed class BlinkerPropertyTests
{
    [Fact]
    public void Random1000Sequences_NeverViolateAnySpecSection4SafetyInvariants()
    {
        var rng = new Random(20260413);
        var session = new SessionInfo("test_car", "Test Car", "test_track", 8000f, 6, 900.0f);
        var inputState = new InputStateStore();

        for (var seq = 0; seq < 1000; seq++)
        {
            var shadowMode = (seq % 2) == 0;
            var comfortEnabled = (seq % 3) == 0;
            var settings = new BlinkerSettings
            {
                TrackingSource = shadowMode ? TrackingSourceMode.Shadow : TrackingSourceMode.Telemetry,
                ComfortEnabled = comfortEnabled,
                ComfortDuration = 1.5,
                ComfortMinSpeed = 50.0f,
                Cooldown = 0.35,
                ConfirmTimeout = 0.50,
                ArmDwell = 0.10,
                HazardBlocksLR = true
            }.Clamp();

            var tracker = new IndicatorTracker();
            var sm = new BlinkerStateMachine();

            var now = 0.0;
            var steerDeg = 0.0f;
            var speedKmh = 60.0f;
            var telIndicator = IndicatorState.Off;
            var prevTracked = IndicatorState.Off;
            var emitsThisActivation = 0;
            var lastEmitTime = double.NegativeInfinity;
            var tActivation = 0.0;

            for (var step = 0; step < 120; step++)
            {
                now += 0.05; // 20 Hz, 6 seconds per sequence
                steerDeg = Math.Clamp(steerDeg + (float)((rng.NextDouble() * 2.0 - 1.0) * 60.0), -360f, 360f);
                if (rng.NextDouble() < 0.1)
                {
                    speedKmh = rng.NextDouble() < 0.5 ? 25f : 85f;
                }

                var steerAvailable = rng.NextDouble() > 0.05;
                var isFresh = rng.NextDouble() > 0.03;
                var isLive = rng.NextDouble() > 0.02;

                var inputs = new List<LogicalInputEvent>(1);
                if (shadowMode)
                {
                    var r = rng.NextDouble();
                    if (r < 0.08)
                    {
                        inputs.Add(new LogicalInputEvent(IndicatorTracker.LeftInputId, LogicalInputEventType.Pressed, 1f, now));
                    }
                    else if (r < 0.16)
                    {
                        inputs.Add(new LogicalInputEvent(IndicatorTracker.RightInputId, LogicalInputEventType.Pressed, 1f, now));
                    }
                    else if (r < 0.20)
                    {
                        inputs.Add(new LogicalInputEvent(IndicatorTracker.HazardInputId, LogicalInputEventType.Pressed, 1f, now));
                    }
                    else if (r < 0.22)
                    {
                        inputs.Add(new LogicalInputEvent(IndicatorTracker.ResyncInputId, LogicalInputEventType.Pressed, 1f, now));
                    }
                }
                else
                {
                    var r = rng.NextDouble();
                    if (r < 0.10)
                    {
                        telIndicator = (IndicatorState)rng.Next(0, 4);
                    }
                }

                var frame = TelemetryFrame.Empty with
                {
                    Timestamp = now,
                    Status = isLive ? GameStatus.Live : GameStatus.Paused,
                    IsFresh = isFresh,
                    SpeedKmh = speedKmh,
                    SteerDegrees = steerAvailable ? steerDeg : null,
                    Indicators = shadowMode ? null : telIndicator
                };

                var stateBefore = sm.State;
                var dirBefore = sm.Direction;

                tracker.Update(inputs, frame, settings);
                var tracked = tracker.TrackedState;
                var isDirectionSwitch =
                    (prevTracked == IndicatorState.Left && tracked == IndicatorState.Right) ||
                    (prevTracked == IndicatorState.Right && tracked == IndicatorState.Left);

                if (tracked != prevTracked)
                {
                    emitsThisActivation = 0;
                    tActivation = now;
                }

                var steer = SteeringAngleProvider.Resolve(
                    frame,
                    steerAvailable ? session : session with { SteerLockDeg = null },
                    inputState,
                    settings);

                var res = sm.Step(now, frame, steer, tracked, tracker.ActiveSource, settings);

                if (res.EmitCancel != BlinkerDirection.None)
                {
                    // Invariant 1: Never emits while Hazard is active, or within cooldown of previous emit
                    Assert.NotEqual(IndicatorState.Hazard, tracked);
                    Assert.True(now - lastEmitTime >= settings.Cooldown - 1e-9,
                        $"Cooldown violated: dt={now - lastEmitTime:F4}s < {settings.Cooldown:F4}s");

                    // Invariant 2: At most 1 emit per activation in Shadow, at most 2 in Telemetry
                    emitsThisActivation++;
                    var maxAllowed = tracker.ActiveSource == ResolvedTrackingSource.Shadow ? 1 : 2;
                    Assert.True(emitsThisActivation <= maxAllowed,
                        $"Activation emit cap violated: {emitsThisActivation} > {maxAllowed} (source={tracker.ActiveSource})");

                    // Invariant 3: Never emits in Pending unless comfort mode conditions hold
                    if (stateBefore == BlinkerState.Pending)
                    {
                        Assert.True(settings.ComfortEnabled, "Emitted from Pending with comfort disabled");
                        Assert.True(frame.SpeedKmh >= settings.ComfortMinSpeed, "Emitted from Pending below comfort min speed");
                        Assert.True(now - tActivation >= settings.ComfortDuration - 1e-9, "Emitted from Pending before comfortDuration");
                    }

                    // Invariant 4: Never emits when steering source is unavailable
                    Assert.True(steer.Available, "Emitted when steering source unavailable");

                    // Invariant 5: A direction switch never emits
                    Assert.False(isDirectionSwitch, $"Emitted on direction switch {prevTracked} -> {tracked} (prevDir={dirBefore})");

                    lastEmitTime = now;
                    tracker.NotifySelfCancel(res.EmitCancel);
                    if (!shadowMode && rng.NextDouble() < 0.7)
                    {
                        // Simulate game confirming Off most of the time
                        telIndicator = IndicatorState.Off;
                    }
                }

                prevTracked = tracker.TrackedState;
            }
        }
    }
}
