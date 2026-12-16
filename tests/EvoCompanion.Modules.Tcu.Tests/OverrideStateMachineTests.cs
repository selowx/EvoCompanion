using EvoCompanion.Core.Input;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class OverrideStateMachineTests
{
    private sealed class DictInputState : IInputState
    {
        public HashSet<string> Held { get; } = new(StringComparer.Ordinal);
        public bool IsHeld(string id) => Held.Contains(id);
        public float? Axis(string id) => null;
    }

    private static TelemetryFrame LiveFrame(int gear = 3, bool inPit = false) => new()
    {
        Status = GameStatus.Live,
        IsFresh = true,
        Gear = gear,
        InPit = inPit,
        SpeedKmh = 90f,
        Rpm = 4500f,
        MaxRpm = 7500f
    };

    [Fact]
    public void Suspended_EnterOnNotLiveOrPit_AndRestorePreviousActiveState()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings { SuspendInPit = true };
        var sel = TcuSelector.D;
        var mode = TcuMode.Comfort;
        var sig = default(ConditionedSignals);

        // Lock manual first
        sm.Update(1.0, LiveFrame(), in sig, [new LogicalInputEvent("tcu.manual_toggle", LogicalInputEventType.Pressed, 1f, 1.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualLocked, sm.State);

        // Enter pit -> Suspended
        var isAuto = sm.Update(1.1, LiveFrame(inPit: true), in sig, [], state, settings, false, ref sel, ref mode, out _, out var enteredSuspended, out _);
        Assert.False(isAuto);
        Assert.True(enteredSuspended);
        Assert.Equal(TcuState.Suspended, sm.State);

        // Exit pit -> restores ManualLocked
        sm.Update(2.0, LiveFrame(inPit: false), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualLocked, sm.State);
    }

    [Fact]
    public void PaddlePress_EntersManualTemp_ResetsTimer_AndBlocksExpiryWhileCorneringOrBraking()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings { ManualTimeoutSeconds = 8.0 };
        var sel = TcuSelector.D;
        var mode = TcuMode.Comfort;
        var calmSig = default(ConditionedSignals);
        var cornerSig = new ConditionedSignals(0.3f, 0.3f, 0f, 0.3f, 0f, Cornering: true, Braking: false, SteerAbsDeg: 40f);
        var brakeSig = new ConditionedSignals(0f, 0f, 0f, 0f, 0f, Cornering: false, Braking: true, SteerAbsDeg: 0f);

        // Press paddle at t=1.0 -> ManualTemp until t=9.0
        sm.Update(1.0, LiveFrame(3), in calmSig, [new LogicalInputEvent("tcu.paddle_up", LogicalInputEventType.Pressed, 1f, 1.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // Press paddle again at t=5.0 -> resets timer until t=13.0
        sm.Update(5.0, LiveFrame(4), in calmSig, [new LogicalInputEvent("tcu.paddle_down", LogicalInputEventType.Pressed, 1f, 5.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // At t=10.0 still ManualTemp
        sm.Update(10.0, LiveFrame(3), in calmSig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // At t=13.5 while cornering -> still ManualTemp
        sm.Update(13.5, LiveFrame(3), in cornerSig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // At t=14.0 while braking -> still ManualTemp
        sm.Update(14.0, LiveFrame(3), in brakeSig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // At t=14.5 calm -> returns to Auto!
        var isAuto = sm.Update(14.5, LiveFrame(3), in calmSig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.True(isAuto);
        Assert.Equal(TcuState.Auto, sm.State);
    }

    [Fact]
    public void UnexpectedGearChange_WithoutPendingExecutor_EntersManualTemp()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings();
        var sel = TcuSelector.D;
        var mode = TcuMode.Comfort;
        var sig = default(ConditionedSignals);

        sm.Update(1.0, LiveFrame(3), in sig, [], state, settings, executorPendingOrRecent: false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.Auto, sm.State);

        // Gear changes 3 -> 4 when executor IS pending -> stays Auto
        sm.Update(1.1, LiveFrame(4), in sig, [], state, settings, executorPendingOrRecent: true, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.Auto, sm.State);

        // Gear changes 4 -> 3 when executor is NOT pending -> ManualTemp
        sm.Update(2.0, LiveFrame(3), in sig, [], state, settings, executorPendingOrRecent: false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);
    }

    [Fact]
    public void ManualToggleAndModeCycle_BehavePerSpecTable()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings();
        var sel = TcuSelector.D;
        var mode = TcuMode.Comfort;
        var sig = default(ConditionedSignals);

        sm.Update(1.0, LiveFrame(3), in sig, [new LogicalInputEvent("tcu.mode_cycle", LogicalInputEventType.Pressed, 1f, 1.0)], state, settings, false, ref sel, ref mode, out var modeChanged, out _, out _);
        Assert.True(modeChanged);
        Assert.Equal(TcuMode.Sport, mode);
        Assert.Equal(TcuSelector.S, sel);
        Assert.Equal(TcuState.Auto, sm.State);

        sm.Update(1.5, LiveFrame(3), in sig, [new LogicalInputEvent("tcu.manual_toggle", LogicalInputEventType.Pressed, 1f, 1.5)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualLocked, sm.State);

        sm.Update(2.0, LiveFrame(3), in sig, [new LogicalInputEvent("tcu.manual_toggle", LogicalInputEventType.Pressed, 1f, 2.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.Auto, sm.State);
    }

    [Fact]
    public void HoldRightPaddleFor15Seconds_ExitsManualTempAndManualLockedBackToAuto()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings { PaddleHoldToAutoSeconds = 1.5 };
        var sel = TcuSelector.S;
        var mode = TcuMode.Sport;
        var sig = default(ConditionedSignals);

        // Enter ManualTemp via paddle press
        sm.Update(1.0, LiveFrame(3), in sig, [new LogicalInputEvent("tcu.paddle_up", LogicalInputEventType.Pressed, 1f, 1.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // Hold right paddle for 1.0 s -> still ManualTemp
        state.Held.Add("tcu.paddle_up");
        sm.Update(2.0, LiveFrame(3), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        sm.Update(3.0, LiveFrame(3), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // Hold reaches 1.5 s (t=3.5) -> immediately returns to Auto!
        sm.Update(3.55, LiveFrame(3), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.Auto, sm.State);

        // Release, enter ManualLocked, then hold right paddle for 1.5 s -> returns to Auto
        state.Held.Remove("tcu.paddle_up");
        sm.Update(4.0, LiveFrame(3), in sig, [new LogicalInputEvent("tcu.manual_toggle", LogicalInputEventType.Pressed, 1f, 4.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualLocked, sm.State);

        state.Held.Add("tcu.paddle_up");
        sm.Update(5.0, LiveFrame(3), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        sm.Update(6.55, LiveFrame(3), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.Auto, sm.State);
    }

    [Fact]
    public void ManualAntiStall_DownshiftsHighGearWhenStopping_AndFullThrottleLimiterGuardHandlesBounce()
    {
        var planner = new ShiftPlanner();
        var settings = new TcuSettings();
        var profile = settings.Sport;
        var curves = new ShiftCurves(profile.UpshiftRpmRatio, profile.DownshiftRpmRatio);
        var learner = new GearRatioLearner();

        // Stopping in 5th gear in Manual mode -> anti-stall requests Downshift
        var stoppingInput = new PlannerInput
        {
            Time = 10.0,
            Dt = 0.05,
            Frame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, Gear = 5, Rpm = 900f, MaxRpm = 7000f, SpeedKmh = 4.0f, Throttle = 0f },
            Signals = default,
            Settings = settings,
            Profile = profile,
            Curves = curves,
            Learner = learner,
            LastShiftTime = 0.0,
            LastUpshiftTime = 0.0,
            MaxGear = 6,
            Selector = TcuSelector.S
        };

        var antiStall = planner.EvaluateManualAntiStall(in stoppingInput);
        Assert.Equal(ShiftDecisionKind.Down, antiStall.Kind);
        Assert.Equal(ShiftDecisionReason.LowSpeedStop, antiStall.Reason);

        // Full throttle + cornering hold + bouncing around 96.5%..95.5% of MaxRpm -> LimiterGuard still upshifts!
        var decision = ShiftDecision.None();
        for (var i = 0; i < 12; i++)
        {
            var rpm = (i % 3 == 1) ? 6700f : 6770f; // 0.957 / 0.967 bounce
            var input = new PlannerInput
            {
                Time = 20.0 + i * 0.03,
                Dt = 0.03,
                Frame = TelemetryFrame.Empty with { Status = GameStatus.Live, IsFresh = true, Gear = 2, Rpm = rpm, MaxRpm = 7000f, SpeedKmh = 110f, Throttle = 1.0f },
                Signals = new ConditionedSignals(1.0f, 1.0f, 0f, 1.0f, 0f, Cornering: true, Braking: false, SteerAbsDeg: 30f),
                Settings = settings,
                Profile = profile,
                Curves = curves,
                Learner = learner,
                Holds = TcuHoldFlags.Cornering,
                LastShiftTime = 0.0,
                LastUpshiftTime = 0.0,
                MaxGear = 6,
                Selector = TcuSelector.S
            };

            decision = planner.Evaluate(in input);
            if (decision.Kind == ShiftDecisionKind.Up)
            {
                break;
            }
        }

        Assert.Equal(ShiftDecisionKind.Up, decision.Kind);
        Assert.Equal(ShiftDecisionReason.LimiterGuard, decision.Reason);
    }

    [Fact]
    public void NeutralAndReverseAtStop_YieldsWhileInNOrR_AndReturnsToAutoImmediatelyOnShiftToFirst()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings { ManualTimeoutSeconds = 8.0 };
        var sel = TcuSelector.S;
        var mode = TcuMode.Sport;
        var sig = default(ConditionedSignals);

        // Stopped in 1st (Auto)
        sm.Update(1.0, LiveFrame(1), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.Auto, sm.State);

        // Driver shifts 1 -> N with Left Paddle -> yields in ManualTemp (does not fight Neutral)
        sm.Update(2.0, LiveFrame(0), in sig, [new LogicalInputEvent("tcu.paddle_down", LogicalInputEventType.Pressed, 1f, 2.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // Sitting in Neutral for 20 seconds (> 8 s timeout) -> stays yielded, never auto-shifts out of Neutral
        sm.Update(22.0, LiveFrame(0), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // Driver shifts N -> 1 with Right Paddle (same tick or next tick) -> immediately returns to Auto!
        sm.Update(23.0, LiveFrame(1), in sig, [new LogicalInputEvent("tcu.paddle_up", LogicalInputEventType.Pressed, 1f, 23.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.Auto, sm.State);

        // Also verify when paddle_up arrives 1 tick BEFORE telemetry updates 0 -> 1
        sm.Update(25.0, LiveFrame(0), in sig, [new LogicalInputEvent("tcu.paddle_down", LogicalInputEventType.Pressed, 1f, 25.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        sm.Update(26.0, LiveFrame(0), in sig, [new LogicalInputEvent("tcu.paddle_up", LogicalInputEventType.Pressed, 1f, 26.0)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        sm.Update(26.02, LiveFrame(1), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.Auto, sm.State);
    }

    [Fact]
    public void DownshiftFrom2ndTo1st_WithBriefMidShiftNeutralGap_StaysInManualTemp()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings { ManualTimeoutSeconds = 8.0 };
        var sel = TcuSelector.S;
        var mode = TcuMode.Sport;
        var sig = default(ConditionedSignals);

        // Driving in 2nd gear in ManualTemp
        sm.Update(1.00, LiveFrame(2), in sig, [new LogicalInputEvent("tcu.paddle_down", LogicalInputEventType.Pressed, 1f, 1.00)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // Driver pulls Left Paddle to downshift 2nd -> 1st; AC EVO briefly reports Gear = 0 (Neutral) for 80 ms during shift cut
        sm.Update(3.00, LiveFrame(2), in sig, [new LogicalInputEvent("tcu.paddle_down", LogicalInputEventType.Pressed, 1f, 3.00)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        sm.Update(3.02, LiveFrame(0), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        sm.Update(3.06, LiveFrame(0), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        sm.Update(3.10, LiveFrame(1), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);

        // Must stay in ManualTemp with refreshed timeout (NOT exit to Auto!)
        Assert.Equal(TcuState.ManualTemp, sm.State);
        Assert.True(sm.GetManualRemainingSeconds(3.10) > 7.5);
    }

    [Fact]
    public void FormatGearBadge_NeutralAndReverseAreAlwaysPlainNAndR_AndModesHaveDistinctPrefix()
    {
        TcuDiagnostics MakeDiag(TcuState st, TcuMode mode, int gear) => new(
            st, mode, TcuSelector.D, gear, gear, 0f, 0f, 0f, 0f, 0f, 0f, 0f,
            TcuHoldFlags.None, new Dictionary<int, (float K, bool Valid)>(), ShiftDecision.None(), 0, 0);

        Assert.Equal("N", UI.TcuViewModel.FormatGearBadge(MakeDiag(TcuState.ManualTemp, TcuMode.Sport, 0)));
        Assert.Equal("R", UI.TcuViewModel.FormatGearBadge(MakeDiag(TcuState.ManualTemp, TcuMode.Sport, -1)));
        Assert.Equal("N", UI.TcuViewModel.FormatGearBadge(MakeDiag(TcuState.Auto, TcuMode.Comfort, 0)));
        Assert.Equal("R", UI.TcuViewModel.FormatGearBadge(MakeDiag(TcuState.Auto, TcuMode.Track, -1)));
        Assert.Equal("D3", UI.TcuViewModel.FormatGearBadge(MakeDiag(TcuState.Auto, TcuMode.Comfort, 3)));
        Assert.Equal("S3", UI.TcuViewModel.FormatGearBadge(MakeDiag(TcuState.Auto, TcuMode.Sport, 3)));
        Assert.Equal("T3", UI.TcuViewModel.FormatGearBadge(MakeDiag(TcuState.Auto, TcuMode.Track, 3)));
        Assert.Equal("M3", UI.TcuViewModel.FormatGearBadge(MakeDiag(TcuState.ManualTemp, TcuMode.Sport, 3)));
    }

    [Fact]
    public void GameDriveModeMapper_MapsAcEvoModeNamesAndIndices()
    {
        Assert.True(GameDriveModeMapper.TryMap("RS2", 0, 1, out var rs2));
        Assert.Equal(TcuMode.Track, rs2);

        Assert.True(GameDriveModeMapper.TryMap("RS1", 0, 1, out var rs1));
        Assert.Equal(TcuMode.Sport, rs1);

        Assert.True(GameDriveModeMapper.TryMap("Comfort", 0, 2, out var comf));
        Assert.Equal(TcuMode.Comfort, comf);

        Assert.True(GameDriveModeMapper.TryMap("Corsa", 2, 2, out var corsa));
        Assert.Equal(TcuMode.Track, corsa);

        Assert.True(GameDriveModeMapper.TryMap("Strada", 0, 2, out var strada));
        Assert.Equal(TcuMode.Comfort, strada);
    }

    [Fact]
    public void AdaptiveModeController_BoostsOnSpiritedDrivingAndRelaxesWhenCalm()
    {
        var adaptive = new AdaptiveModeController();
        var settings = new TcuSettings { AdaptiveModeEnabled = true, AdaptiveRelaxSeconds = 5.0 };

        var hardFrame = TelemetryFrame.Empty with
        {
            Status = GameStatus.Live,
            IsFresh = true,
            SpeedKmh = 110f,
            Throttle = 0.95f,
            LatG = 0.65f
        };

        // 1.5 s of hard driving from Comfort -> boosts to Sport
        var eff = TcuMode.Comfort;
        for (var i = 0; i < 15; i++)
        {
            eff = adaptive.Evaluate(TcuMode.Comfort, in hardFrame, settings, 0.1);
        }

        Assert.Equal(TcuMode.Sport, eff);
        Assert.True(adaptive.IsBoosted);

        // 6 s of calm cruising -> relaxes back to Comfort
        var calmFrame = hardFrame with { Throttle = 0.25f, LatG = 0.05f, LongG = 0.0f };
        for (var i = 0; i < 60; i++)
        {
            eff = adaptive.Evaluate(TcuMode.Comfort, in calmFrame, settings, 0.1);
        }

        Assert.Equal(TcuMode.Comfort, eff);
        Assert.False(adaptive.IsBoosted);
    }

    [Fact]
    public void BothPaddlesCombo_CyclesModeAndRollsBackAccidentalManualTemp()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings { BothPaddlesCycleMode = true };
        var sel = TcuSelector.D;
        var mode = TcuMode.Comfort;
        var sig = default(ConditionedSignals);

        sm.Update(1.0, LiveFrame(3), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);

        // First paddle arrives 50 ms before second paddle
        state.Held.Add("tcu.paddle_left");
        state.Held.Add("tcu.paddle_down");
        sm.Update(2.00, LiveFrame(3), in sig, [new LogicalInputEvent("tcu.paddle_down", LogicalInputEventType.Pressed, 1f, 2.00)], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.ManualTemp, sm.State);

        // Second paddle arrives 50 ms later -> cycles Comfort -> Sport AND restores Auto!
        state.Held.Add("tcu.paddle_up");
        sm.Update(2.05, LiveFrame(3), in sig, [new LogicalInputEvent("tcu.paddle_up", LogicalInputEventType.Pressed, 1f, 2.05)], state, settings, false, ref sel, ref mode, out var modeChanged, out _, out _);
        Assert.True(modeChanged);
        Assert.Equal(TcuMode.Sport, mode);
        Assert.Equal(TcuState.Auto, sm.State);
    }

    [Fact]
    public void ModeCycleCombo_ImmediateInGameGearJumpWithinGraceWindow_StaysAuto()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings();
        var sel = TcuSelector.D;
        var mode = TcuMode.Comfort;
        var sig = default(ConditionedSignals);

        sm.Update(1.00, LiveFrame(3), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);

        // User triggers mode_cycle via Wheel Btn + Paddle Up combo
        sm.Update(2.00, LiveFrame(3), in sig, [new LogicalInputEvent("tcu.mode_cycle", LogicalInputEventType.Pressed, 1f, 2.00)], state, settings, false, ref sel, ref mode, out var modeChanged, out _, out _);
        Assert.True(modeChanged);
        Assert.Equal(TcuMode.Sport, mode);
        Assert.Equal(TcuState.Auto, sm.State);

        // 50 ms later AC EVO shifts 3 -> 4 from the physical paddle press -> stays Auto (not trapped in ManualTemp)
        sm.Update(2.05, LiveFrame(4), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.Auto, sm.State);
    }
}
