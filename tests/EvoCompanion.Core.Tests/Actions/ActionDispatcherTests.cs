using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Actions.Gates;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Timing;
using Xunit;

namespace EvoCompanion.Core.Tests.Actions;

public sealed class ActionDispatcherTests
{
    private sealed class FakeForegroundProbe : IForegroundProbe
    {
        public bool IsGameForeground { get; set; } = true;
    }

    private static (
        ActionDispatcher Dispatcher,
        ManualClock Clock,
        NullEmitter Emitter,
        MasterEnableGate MasterGate,
        KillSwitchGate KillGate,
        TelemetryHub Hub,
        FakeForegroundProbe FgProbe,
        List<ActionFeedback> Feedback) CreateFixture()
    {
        var clock = new ManualClock(10.0);
        var emitter = new NullEmitter();
        var master = new MasterEnableGate(true);
        var kill = new KillSwitchGate();
        var hub = new TelemetryHub();
        hub.Publish(new TelemetryFrame { Status = GameStatus.Live, IsFresh = true });
        var fg = new FakeForegroundProbe { IsGameForeground = true };

        var gates = new IActionGate[]
        {
            master,
            kill,
            new GameLiveGate(hub),
            new ForegroundGate(fg)
        };

        var bindings = new Dictionary<string, OutputBinding>
        {
            ["tcu.shift_up"] = new KeyOutput(0x1E),
            ["tcu.slot_1"] = new VJoyButtonOutput(1, 1),
            ["blinker.cancel_left"] = new VJoyButtonOutput(1, 2)
        };

        var defs = new Dictionary<string, LogicalActionDef>
        {
            ["tcu.shift_up"] = new("tcu.shift_up", "Shift Up", ActionKind.Pulse, 40),
            ["tcu.slot_1"] = new("tcu.slot_1", "Slot 1", ActionKind.Hold),
            ["blinker.cancel_left"] = new("blinker.cancel_left", "Cancel Left", ActionKind.Pulse, 60)
        };

        var feedback = new List<ActionFeedback>();
        var dispatcher = new ActionDispatcher(clock, emitter, gates, bindings, defs, kill);
        dispatcher.FeedbackProduced += fb => feedback.Add(fb);

        return (dispatcher, clock, emitter, master, kill, hub, fg, feedback);
    }

    [Fact]
    public void Pump_PulseTiming_EmitsDownAtTAndUpAtTPlus40Ms()
    {
        var (dispatcher, clock, emitter, _, _, _, _, feedback) = CreateFixture();
        var sink = new ActionSinkForModule("tcu", dispatcher);

        sink.Pulse("tcu.shift_up");
        dispatcher.Pump();

        Assert.Equal(["KeyDown:30:False"], emitter.Events);
        Assert.Single(feedback);
        Assert.Equal(ActionResult.Sent, feedback[0].Result);

        clock.Advance(0.039);
        dispatcher.Pump();
        Assert.Equal(["KeyDown:30:False"], emitter.Events);

        clock.Advance(0.002);
        dispatcher.Pump();
        Assert.Equal(["KeyDown:30:False", "KeyUp:30:False"], emitter.Events);
    }

    [Fact]
    public void Pump_GameNotLive_DropsWithGameNotLiveAndNoEmitterCall()
    {
        var (dispatcher, _, emitter, _, _, hub, _, feedback) = CreateFixture();
        hub.Publish(new TelemetryFrame { Status = GameStatus.Menu, IsFresh = true });

        var sink = new ActionSinkForModule("tcu", dispatcher);
        sink.Pulse("tcu.shift_up");
        dispatcher.Pump();

        Assert.Empty(emitter.Events);
        Assert.Single(feedback);
        Assert.Equal(ActionResult.Dropped, feedback[0].Result);
        Assert.Equal("GameNotLive", feedback[0].Reason);
    }

    [Fact]
    public void Pump_Gates_DropWithExpectedReasons()
    {
        var (dispatcher, _, emitter, master, kill, _, _, feedback) = CreateFixture();
        var sink = new ActionSinkForModule("tcu", dispatcher);

        master.Enabled = false;
        sink.Pulse("tcu.shift_up");
        dispatcher.Pump();
        Assert.Equal("MasterDisabled", feedback[^1].Reason);

        master.Enabled = true;
        kill.Engage();
        sink.Pulse("tcu.shift_up");
        dispatcher.Pump();
        Assert.Equal("KillSwitch", feedback[^1].Reason);
        Assert.DoesNotContain(emitter.Events, e => e.StartsWith("KeyDown", StringComparison.Ordinal));
    }

    [Fact]
    public void Pump_ForegroundGate_OnlyAffectsKeyOutputNotVJoy()
    {
        var (dispatcher, _, emitter, _, _, _, fg, feedback) = CreateFixture();
        fg.IsGameForeground = false;
        var sink = new ActionSinkForModule("tcu", dispatcher);

        sink.Pulse("tcu.shift_up"); // KeyOutput -> dropped
        sink.Hold("tcu.slot_1");    // VJoyButtonOutput -> allowed
        dispatcher.Pump();

        Assert.Equal(ActionResult.Dropped, feedback[0].Result);
        Assert.Equal("NotForeground", feedback[0].Reason);
        Assert.Equal(ActionResult.Sent, feedback[1].Result);
        Assert.Equal(["VJoyBtn:1:1:1"], emitter.Events);
    }

    [Fact]
    public void Pump_RateLimit_DropsSecondPulseWithin30Ms()
    {
        var (dispatcher, clock, _, _, _, _, _, feedback) = CreateFixture();
        var sink = new ActionSinkForModule("tcu", dispatcher);

        sink.Pulse("tcu.shift_up");
        dispatcher.Pump();
        Assert.Equal(ActionResult.Sent, feedback[^1].Result);

        clock.Advance(0.015);
        sink.Pulse("tcu.shift_up");
        dispatcher.Pump();
        Assert.Equal(ActionResult.Dropped, feedback[^1].Result);
        Assert.Equal("RateLimited", feedback[^1].Reason);

        clock.Advance(0.020);
        sink.Pulse("tcu.shift_up");
        dispatcher.Pump();
        Assert.Equal(ActionResult.Sent, feedback[^1].Result);
    }

    [Fact]
    public void Pump_PerModuleReleaseAll_IsolatesModules()
    {
        var (dispatcher, _, emitter, _, _, _, _, _) = CreateFixture();
        var tcuSink = new ActionSinkForModule("tcu", dispatcher);
        var blinkerSink = new ActionSinkForModule("blinker", dispatcher);

        tcuSink.Hold("tcu.slot_1");
        blinkerSink.Hold("blinker.cancel_left");
        dispatcher.Pump();

        emitter.Clear();
        tcuSink.ReleaseAll();
        dispatcher.Pump();

        Assert.Equal(["VJoyBtn:1:1:0"], emitter.Events);
    }

    [Fact]
    public void KillSwitch_Engaged_ReleasesAllHeldOutputs()
    {
        var (dispatcher, _, emitter, _, kill, _, _, _) = CreateFixture();
        var sink = new ActionSinkForModule("tcu", dispatcher);

        sink.Hold("tcu.slot_1");
        dispatcher.Pump();
        emitter.Clear();

        kill.Engage();

        Assert.Contains("VJoyBtn:1:1:0", emitter.Events);
        Assert.Contains("ReleaseAll", emitter.Events);
    }

    [Fact]
    public void Pump_UnboundAction_DropsWithUnbound()
    {
        var (dispatcher, _, emitter, _, _, _, _, feedback) = CreateFixture();
        var sink = new ActionSinkForModule("tcu", dispatcher);

        sink.Pulse("tcu.nonexistent");
        dispatcher.Pump();

        Assert.Empty(emitter.Events);
        Assert.Single(feedback);
        Assert.Equal(ActionResult.Dropped, feedback[0].Result);
        Assert.Equal("Unbound", feedback[0].Reason);
    }
}
