using EvoCompanion.Core.Input;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Modules.Tcu.Logic;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class HShifterModeTests
{
    private sealed class DictInputState : IInputState
    {
        public HashSet<string> Held { get; } = new(StringComparer.Ordinal);
        public bool IsHeld(string id) => Held.Contains(id);
        public float? Axis(string id) => null;
    }

    private static TelemetryFrame LiveFrame(int gear = 3) => new()
    {
        Status = GameStatus.Live, IsFresh = true, Gear = gear, SpeedKmh = 80f, Rpm = 4000f, MaxRpm = 7500f
    };

    [Fact]
    public void AutoYield_EntersYieldHWhenGateHeld_AndResumesAfter03sNeutral()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings { HShifterMode = HShifterMode.AutoYield, YieldResume = YieldResumeMode.AutoNeutral };
        var sel = TcuSelector.D;
        var mode = TcuMode.Comfort;
        var sig = default(ConditionedSignals);

        state.Held.Add("tcu.gate_3");
        var isAuto = sm.Update(1.0, LiveFrame(), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out var enteredYield);
        Assert.False(isAuto);
        Assert.True(enteredYield);
        Assert.Equal(TcuState.YieldH, sm.State);

        // Release gate at t=2.0 -> still YieldH at 2.25
        state.Held.Clear();
        sm.Update(2.0, LiveFrame(), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        sm.Update(2.25, LiveFrame(), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuState.YieldH, sm.State);

        // At t=2.31 (>= 0.3 s) -> resumes Auto!
        isAuto = sm.Update(2.31, LiveFrame(), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.True(isAuto);
        Assert.Equal(TcuState.Auto, sm.State);
    }

    [Fact]
    public void PrndMode_MapsGatesToSelectorAndRespectsNeutralBehavior()
    {
        var sm = new OverrideStateMachine();
        var state = new DictInputState();
        var settings = new TcuSettings
        {
            HShifterMode = HShifterMode.Prnd,
            PrndNeutral = PrndNeutralBehavior.HoldLast
        };
        var sel = TcuSelector.D;
        var mode = TcuMode.Comfort;
        var sig = default(ConditionedSignals);

        // Gate 2 -> Sport (S)
        state.Held.Add("tcu.gate_2");
        sm.Update(1.0, LiveFrame(), in sig, [], state, settings, false, ref sel, ref mode, out var changed, out _, out _);
        Assert.True(changed);
        Assert.Equal(TcuSelector.S, sel);
        Assert.Equal(TcuMode.Sport, mode);

        // Release gate with HoldLast -> stays S
        state.Held.Clear();
        sm.Update(1.1, LiveFrame(), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuSelector.S, sel);

        // Gate 4 -> ManualLocked (M)
        state.Held.Add("tcu.gate_4");
        sm.Update(1.2, LiveFrame(), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuSelector.M, sel);
        Assert.Equal(TcuState.ManualLocked, sm.State);

        // Gate R -> R (back to active Auto so Selector R safety check runs in ShiftPlanner)
        state.Held.Clear();
        state.Held.Add("tcu.gate_R");
        sm.Update(1.3, LiveFrame(), in sig, [], state, settings, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuSelector.R, sel);
        Assert.Equal(TcuState.Auto, sm.State);

        // With PrndNeutral = Neutral, releasing all gates selects N
        state.Held.Clear();
        var settingsN = settings with { PrndNeutral = PrndNeutralBehavior.Neutral };
        sm.Update(1.4, LiveFrame(), in sig, [], state, settingsN, false, ref sel, ref mode, out _, out _, out _);
        Assert.Equal(TcuSelector.N, sel);
    }
}
