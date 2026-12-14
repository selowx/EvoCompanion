using System.Text.Json;
using System.Text.Json.Nodes;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Blinker.Logic;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvoCompanion.Modules.Blinker.Tests;

public sealed class BlinkerStateMachineTests
{
    private static readonly SessionInfo DefaultSession = new("road_car", "Road Car", "city", 7500f, 6, 900.0f);

    [Fact]
    public void RightTurn90ThenUnwind_EmitsExactlyOneCancelRightAtReturnThreshold()
    {
        var harness = new BlinkerHarness(new BlinkerSettings());

        // Turn on right indicator at 0 deg
        harness.Tick(0.00, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right);
        Assert.Equal(Logic.BlinkerState.Pending, harness.LastDiag!.State);

        // Turn right to 90 deg and hold past armDwell (0.10 s)
        harness.Tick(0.10, steerDeg: 60f, speedKmh: 35f, indicators: IndicatorState.Right);
        harness.Tick(0.25, steerDeg: 90f, speedKmh: 35f, indicators: IndicatorState.Right);
        Assert.Equal(Logic.BlinkerState.Armed, harness.LastDiag!.State);
        Assert.Empty(harness.Emitted);

        // Still above return threshold (18 deg) -> no emit
        harness.Tick(0.40, steerDeg: 25f, speedKmh: 35f, indicators: IndicatorState.Right);
        Assert.Empty(harness.Emitted);

        // Cross return threshold -> emit cancel_right
        harness.Tick(0.50, steerDeg: 17f, speedKmh: 35f, indicators: IndicatorState.Right);
        Assert.Single(harness.Emitted);
        Assert.Equal(BlinkerModule.CancelRightActionId, harness.Emitted[0]);
        Assert.Equal(Logic.BlinkerState.Cancelling, harness.LastDiag!.State);

        // Telemetry confirms Off -> Cooldown -> Off
        harness.Tick(0.55, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Off);
        Assert.Equal(Logic.BlinkerState.Cooldown, harness.LastDiag!.State);
        Assert.Single(harness.Emitted);
    }

    [Fact]
    public void LaneChangeAt10Deg_ComfortOffVsOnSpeedGate_BehavesPerSpec()
    {
        // Comfort off -> no emit even after 5 s at 80 km/h
        var offHarness = new BlinkerHarness(new BlinkerSettings { ComfortEnabled = false });
        for (var i = 0; i <= 50; i++)
        {
            offHarness.Tick(i * 0.1, steerDeg: 10f, speedKmh: 80f, indicators: IndicatorState.Right);
        }

        Assert.Empty(offHarness.Emitted);

        // Comfort on at 80 km/h -> emits after comfortDuration (3.0 s)
        var onFastHarness = new BlinkerHarness(new BlinkerSettings
        {
            ComfortEnabled = true,
            ComfortDuration = 3.0,
            ComfortMinSpeed = 50.0f
        });
        for (var i = 0; i < 30; i++)
        {
            onFastHarness.Tick(i * 0.1, steerDeg: 10f, speedKmh: 80f, indicators: IndicatorState.Right);
        }

        Assert.Empty(onFastHarness.Emitted);
        onFastHarness.Tick(3.05, steerDeg: 5f, speedKmh: 80f, indicators: IndicatorState.Right);
        Assert.Single(onFastHarness.Emitted);
        Assert.Equal(BlinkerModule.CancelRightActionId, onFastHarness.Emitted[0]);

        // Comfort on at 30 km/h -> below min speed -> no emit
        var onSlowHarness = new BlinkerHarness(new BlinkerSettings
        {
            ComfortEnabled = true,
            ComfortDuration = 3.0,
            ComfortMinSpeed = 50.0f
        });
        for (var i = 0; i <= 50; i++)
        {
            onSlowHarness.Tick(i * 0.1, steerDeg: 10f, speedKmh: 30f, indicators: IndicatorState.Right);
        }

        Assert.Empty(onSlowHarness.Emitted);
    }

    [Fact]
    public void HazardOnAtAnyPoint_NeverEmitsWhileActive()
    {
        var harness = new BlinkerHarness(new BlinkerSettings { ComfortEnabled = true });

        // Arm Right, then switch to Hazard before unwinding
        harness.Tick(0.00, steerDeg: 0f, speedKmh: 60f, indicators: IndicatorState.Right);
        harness.Tick(0.10, steerDeg: 70f, speedKmh: 60f, indicators: IndicatorState.Right);
        harness.Tick(0.25, steerDeg: 70f, speedKmh: 60f, indicators: IndicatorState.Right);
        Assert.Equal(Logic.BlinkerState.Armed, harness.LastDiag!.State);

        harness.Tick(0.30, steerDeg: 70f, speedKmh: 60f, indicators: IndicatorState.Hazard);
        Assert.Equal(Logic.BlinkerState.Hazard, harness.LastDiag!.State);

        for (var i = 1; i <= 50; i++)
        {
            harness.Tick(0.30 + i * 0.1, steerDeg: 0f, speedKmh: 80f, indicators: IndicatorState.Hazard);
        }

        Assert.Empty(harness.Emitted);
    }

    [Fact]
    public void LeftToRightSwitch_NeverEmitsOnSwitchAndCancelsRightOnlyAfterTurn()
    {
        var harness = new BlinkerHarness(new BlinkerSettings());

        // Arm Left (-70 deg)
        harness.Tick(0.00, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Left);
        harness.Tick(0.10, steerDeg: -70f, speedKmh: 40f, indicators: IndicatorState.Left);
        harness.Tick(0.25, steerDeg: -70f, speedKmh: 40f, indicators: IndicatorState.Left);
        Assert.Equal(Logic.BlinkerState.Armed, harness.LastDiag!.State);

        // Switch directly to Right -> clean reset to Pending(Right), zero emits
        harness.Tick(0.30, steerDeg: -10f, speedKmh: 40f, indicators: IndicatorState.Right);
        Assert.Equal(Logic.BlinkerState.Pending, harness.LastDiag!.State);
        Assert.Equal(Logic.BlinkerDirection.Right, harness.LastDiag!.Direction);
        Assert.Empty(harness.Emitted);

        // Complete a right turn -> cancels right only
        harness.Tick(0.40, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right);
        harness.Tick(0.55, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right);
        Assert.Equal(Logic.BlinkerState.Armed, harness.LastDiag!.State);

        harness.Tick(0.65, steerDeg: 10f, speedKmh: 40f, indicators: IndicatorState.Right);
        Assert.Single(harness.Emitted);
        Assert.Equal(BlinkerModule.CancelRightActionId, harness.Emitted[0]);
    }

    [Fact]
    public void ShadowMode_EmitsOnceAndNeverRetries()
    {
        var harness = new BlinkerHarness(new BlinkerSettings { TrackingSource = Logic.TrackingSourceMode.Shadow });

        // Press Left button
        harness.Tick(0.00, steerDeg: 0f, speedKmh: 40f, indicators: null,
            inputs: [new LogicalInputEvent(Logic.IndicatorTracker.LeftInputId, LogicalInputEventType.Pressed, 1f, 0.00)]);
        harness.Tick(0.10, steerDeg: -80f, speedKmh: 40f, indicators: null);
        harness.Tick(0.25, steerDeg: -80f, speedKmh: 40f, indicators: null);
        harness.Tick(0.35, steerDeg: -5f, speedKmh: 40f, indicators: null);

        Assert.Single(harness.Emitted);
        Assert.Equal(BlinkerModule.CancelLeftActionId, harness.Emitted[0]);

        // Advance well past confirmTimeout -> must NEVER retry
        for (var i = 1; i <= 20; i++)
        {
            harness.Tick(0.35 + i * 0.1, steerDeg: 0f, speedKmh: 40f, indicators: null);
        }

        Assert.Single(harness.Emitted);
        Assert.Empty(harness.Warnings);
    }

    [Fact]
    public void TelemetryMode_RetriesOnceWhenFresh_NoRetryWhenStale_WarnsAfterExhaust()
    {
        // Part A: Fresh telemetry stays Right -> retries once at confirmTimeout, then warns after exhaust
        var freshHarness = new BlinkerHarness(new BlinkerSettings
        {
            TrackingSource = Logic.TrackingSourceMode.Telemetry,
            ConfirmTimeout = 0.60
        });

        freshHarness.Tick(0.00, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right);
        freshHarness.Tick(0.10, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right);
        freshHarness.Tick(0.25, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right);
        freshHarness.Tick(0.30, steerDeg: 10f, speedKmh: 40f, indicators: IndicatorState.Right); // Emit #1 at t=0.30
        Assert.Single(freshHarness.Emitted);

        freshHarness.Tick(0.85, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right); // 0.55 s < 0.60 s
        Assert.Single(freshHarness.Emitted);

        freshHarness.Tick(0.95, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right); // 0.65 s >= 0.60 s -> Retry #1
        Assert.Equal(2, freshHarness.Emitted.Count);
        Assert.Empty(freshHarness.Warnings);

        freshHarness.Tick(1.60, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right); // Exhausted -> Off + Warn
        Assert.Equal(2, freshHarness.Emitted.Count);
        Assert.Single(freshHarness.Warnings);
        Assert.Equal(Logic.BlinkerState.Off, freshHarness.LastDiag!.State);

        // Even if telemetry continues showing Right for this same activation, no 3rd emit
        freshHarness.Tick(2.00, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right);
        freshHarness.Tick(2.20, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right);
        freshHarness.Tick(2.30, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right);
        Assert.Equal(2, freshHarness.Emitted.Count);

        // Part B: Stale telemetry during Cancelling -> Inactive, zero retries
        var staleHarness = new BlinkerHarness(new BlinkerSettings
        {
            TrackingSource = Logic.TrackingSourceMode.Telemetry,
            ConfirmTimeout = 0.60
        });

        staleHarness.Tick(0.00, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right, isFresh: true);
        staleHarness.Tick(0.10, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right, isFresh: true);
        staleHarness.Tick(0.25, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right, isFresh: true);
        staleHarness.Tick(0.30, steerDeg: 10f, speedKmh: 40f, indicators: IndicatorState.Right, isFresh: true);
        Assert.Single(staleHarness.Emitted);

        staleHarness.Tick(1.00, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right, isFresh: false);
        Assert.Single(staleHarness.Emitted);
        Assert.Equal(Logic.BlinkerState.Inactive, staleHarness.LastDiag!.State);
    }

    [Fact]
    public void CooldownBlocksEmitsFor035s_AndArmDwellRejects50msSpike()
    {
        var harness = new BlinkerHarness(new BlinkerSettings { Cooldown = 0.35, ArmDwell = 0.10 });

        // 50 ms spike past thetaArm (50 deg) -> must NOT arm
        harness.Tick(0.00, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right);
        harness.Tick(0.10, steerDeg: 70f, speedKmh: 40f, indicators: IndicatorState.Right);
        harness.Tick(0.15, steerDeg: 70f, speedKmh: 40f, indicators: IndicatorState.Right); // only 50 ms
        harness.Tick(0.16, steerDeg: 10f, speedKmh: 40f, indicators: IndicatorState.Right); // dropped below arm
        Assert.Equal(Logic.BlinkerState.Pending, harness.LastDiag!.State);
        Assert.Empty(harness.Emitted);

        // Now sustain >= 0.10 s -> arm and cancel at t=0.40
        harness.Tick(0.20, steerDeg: 70f, speedKmh: 40f, indicators: IndicatorState.Right);
        harness.Tick(0.32, steerDeg: 70f, speedKmh: 40f, indicators: IndicatorState.Right);
        Assert.Equal(Logic.BlinkerState.Armed, harness.LastDiag!.State);

        harness.Tick(0.40, steerDeg: 10f, speedKmh: 40f, indicators: IndicatorState.Right);
        Assert.Single(harness.Emitted);

        // Confirm Off -> enters Cooldown until 0.41 + 0.35 = 0.76
        harness.Tick(0.41, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Off);
        Assert.Equal(Logic.BlinkerState.Cooldown, harness.LastDiag!.State);

        // Rapid re-activation during cooldown must stay in Cooldown and not emit
        harness.Tick(0.50, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right);
        harness.Tick(0.65, steerDeg: 80f, speedKmh: 40f, indicators: IndicatorState.Right);
        harness.Tick(0.70, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right);
        Assert.Equal(Logic.BlinkerState.Cooldown, harness.LastDiag!.State);
        Assert.Single(harness.Emitted);

        // After cooldown expires (t=0.80) -> leaves Cooldown
        harness.Tick(0.80, steerDeg: 0f, speedKmh: 40f, indicators: IndicatorState.Right);
        Assert.Equal(Logic.BlinkerState.Pending, harness.LastDiag!.State);
    }

    [Fact]
    public void NoSteeringSource_EntersInactiveAndNeverEmits()
    {
        var harness = new BlinkerHarness(
            new BlinkerSettings { ComfortEnabled = true, SteerSource = Logic.SteerSourceMode.Telemetry },
            session: new SessionInfo("car", "Car", "track", 8000f, 6, SteerLockDeg: null));

        for (var i = 0; i <= 40; i++)
        {
            harness.Tick(i * 0.1, steerDeg: null, speedKmh: 80f, indicators: IndicatorState.Right);
        }

        Assert.Equal(Logic.BlinkerState.Inactive, harness.LastDiag!.State);
        Assert.Empty(harness.Emitted);
    }

    [Fact]
    public void ShadowTracker_IgnoresKeypressesWhenPausedOrNotLive()
    {
        var harness = new BlinkerHarness(new BlinkerSettings { TrackingSource = Logic.TrackingSourceMode.Shadow });

        // Pressing Left while game is Paused must NOT toggle shadow state
        harness.Tick(
            0.10,
            steerDeg: 0f,
            speedKmh: 0f,
            indicators: null,
            status: GameStatus.Paused,
            inputs: [new LogicalInputEvent(Logic.IndicatorTracker.LeftInputId, LogicalInputEventType.Pressed, 1f, 0.10)]);

        Assert.Equal(IndicatorState.Off, harness.LastDiag!.TrackedState);

        // Returning to Live still shows Off
        harness.Tick(0.20, steerDeg: 0f, speedKmh: 40f, indicators: null, status: GameStatus.Live);
        Assert.Equal(IndicatorState.Off, harness.LastDiag!.TrackedState);
        Assert.Equal(Logic.BlinkerState.Off, harness.LastDiag!.State);
    }

    [Fact]
    public void ComfortMode_ActivatedAtStoplightOrMidRamp_DoesNotCancelPrematurely()
    {
        var settings = new BlinkerSettings
        {
            ComfortEnabled = true,
            ComfortDuration = 3.0,
            ComfortMinSpeed = 50.0f
        };

        // 1) Activated while stopped at a red light -> accelerating past 50 km/h 4s later must NOT auto-cancel via Comfort
        var stoplightHarness = new BlinkerHarness(settings);
        stoplightHarness.Tick(0.0, steerDeg: 0f, speedKmh: 0f, indicators: IndicatorState.Right);
        stoplightHarness.Tick(4.0, steerDeg: 0f, speedKmh: 0f, indicators: IndicatorState.Right);
        stoplightHarness.Tick(4.1, steerDeg: 5f, speedKmh: 65f, indicators: IndicatorState.Right);
        Assert.Empty(stoplightHarness.Emitted);

        // 2) Activated while cruising at 80 km/h, holding 35 deg on an off-ramp (> ReturnDeg 18) -> waits until straightened
        var rampHarness = new BlinkerHarness(settings);
        for (var i = 0; i <= 40; i++)
        {
            rampHarness.Tick(i * 0.1, steerDeg: 35f, speedKmh: 80f, indicators: IndicatorState.Right);
        }

        Assert.Empty(rampHarness.Emitted);

        // Straighten back near center (10 deg <= 18 deg) -> cancels cleanly
        rampHarness.Tick(4.1, steerDeg: 10f, speedKmh: 80f, indicators: IndicatorState.Right);
        Assert.Single(rampHarness.Emitted);
    }

    [Fact]
    public void BlinkerModule_EstimatesSteeringLockOnlineAndReconcilesDroppedCancelFeedback()
    {
        // Session has SteerLockDeg = null; car reports 135 deg at SteerNormalized = 0.5 -> 540 deg lock!
        // Scaled ArmDeg = 50 * (540 / 900) = 30 deg
        var lockHarness = new BlinkerHarness(
            new BlinkerSettings { ScaleWithLock = true, ArmDeg = 50f, ReturnDeg = 18f, TrackingSource = Logic.TrackingSourceMode.Shadow },
            session: new SessionInfo("gt_car", "GT Car", "track", 8000f, 6, SteerLockDeg: null));

        lockHarness.Tick(0.00, steerDeg: 135f, speedKmh: 60f, indicators: null, steerNormalized: 0.50f);
        Assert.InRange(lockHarness.LastDiag!.ArmThresholdDeg, 29.0f, 31.0f);

        // Shadow press Left, arm at -40 deg, unwind to -5 deg -> emits cancel (RequestId = 1), then Dispatcher drops it
        lockHarness.Tick(0.10, steerDeg: 0f, speedKmh: 60f, indicators: null, steerNormalized: 0f,
            inputs: [new LogicalInputEvent(Logic.IndicatorTracker.LeftInputId, LogicalInputEventType.Pressed, 1f, 0.10)]);
        lockHarness.Tick(0.20, steerDeg: -40f, speedKmh: 60f, indicators: null, steerNormalized: -0.15f);
        lockHarness.Tick(0.35, steerDeg: -40f, speedKmh: 60f, indicators: null, steerNormalized: -0.15f);
        lockHarness.Tick(0.45, steerDeg: -5f, speedKmh: 60f, indicators: null, steerNormalized: -0.02f);
        Assert.Single(lockHarness.Emitted);

        // Feedback reports Dropped -> shadow reverts to Left and no warning emitted
        lockHarness.Tick(0.46, steerDeg: -5f, speedKmh: 60f, indicators: null, steerNormalized: -0.02f,
            feedback: [new ActionFeedback(1, BlinkerModule.CancelLeftActionId, ActionResult.Dropped, "KillSwitch", 0.46)]);
        Assert.Equal(IndicatorState.Left, lockHarness.LastDiag!.TrackedState);
        Assert.Empty(lockHarness.Warnings);
    }

    internal sealed class BlinkerHarness
    {
        private readonly BlinkerModule _module = new();
        private readonly CapturingActionSink _sink = new();
        private readonly CapturingDiagSink _diag = new();
        private readonly InputStateStore _inputState = new();
        private readonly SessionInfo _session;
        private double _lastTime;

        public BlinkerHarness(BlinkerSettings settings, SessionInfo? session = null)
        {
            _session = session ?? DefaultSession;
            var json = JsonSerializer.SerializeToNode(settings) as JsonObject ?? new JsonObject();
            var root = new JsonObject { [BlinkerModule.ModuleId] = json };
            var settingsView = new LayeredSettingsView(() => root, () => null);
            var ctx = new ModuleContext(_sink, _diag, settingsView, new DummyWriter(), NullLogger.Instance);
            _module.Start(ctx);
        }

        public List<string> Emitted => _sink.Pulses;
        public List<string> Warnings => _diag.Warnings;
        public Logic.BlinkerDiagnostics? LastDiag => _diag.LastSnapshot;
        public InputStateStore InputState => _inputState;

        public void Tick(
            double time,
            float? steerDeg,
            float speedKmh,
            IndicatorState? indicators,
            bool isFresh = true,
            GameStatus status = GameStatus.Live,
            IReadOnlyList<LogicalInputEvent>? inputs = null,
            float steerNormalized = 0f,
            IReadOnlyList<ActionFeedback>? feedback = null)
        {
            var dt = Math.Max(0.0, time - _lastTime);
            _lastTime = time;

            var frame = TelemetryFrame.Empty with
            {
                Timestamp = time,
                Status = status,
                IsFresh = isFresh,
                SpeedKmh = speedKmh,
                SteerDegrees = steerDeg,
                SteerNormalized = steerNormalized,
                Indicators = indicators
            };

            var tickCtx = new TickContext
            {
                Time = time,
                Dt = dt,
                Frame = frame,
                Session = _session,
                Inputs = inputs ?? Array.Empty<LogicalInputEvent>(),
                InputState = _inputState,
                HighRate = Array.Empty<HighRateSample>(),
                Feedback = feedback ?? Array.Empty<ActionFeedback>()
            };

            _module.OnTick(in tickCtx);
        }
    }

    private sealed class CapturingActionSink : IActionSink
    {
        private long _nextId;
        public List<string> Pulses { get; } = [];
        public long Pulse(string id, int? ms = null)
        {
            Pulses.Add(id);
            return ++_nextId;
        }

        public long Hold(string id) => ++_nextId;
        public long Release(string id) => ++_nextId;
        public long SetAxis(string id, float v) => ++_nextId;
        public void ReleaseAll() { }
    }

    private sealed class CapturingDiagSink : IDiagnosticsSink
    {
        public Logic.BlinkerDiagnostics? LastSnapshot { get; private set; }
        public List<string> Warnings { get; } = [];

        public void Publish<T>(T snapshot) where T : class
        {
            if (snapshot is Logic.BlinkerDiagnostics d)
            {
                LastSnapshot = d;
            }
        }

        public void Notify(NotificationLevel level, string text)
        {
            if (level >= NotificationLevel.Warning)
            {
                Warnings.Add(text);
            }
        }
    }

    private sealed class DummyWriter : ISettingsWriter
    {
        public void SetCarValue(string section, string key, JsonNode? value) { }
    }
}
