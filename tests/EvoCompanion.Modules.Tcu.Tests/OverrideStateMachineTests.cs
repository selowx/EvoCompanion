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
}
