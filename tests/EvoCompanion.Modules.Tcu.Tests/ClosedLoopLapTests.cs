using System.Text.Json.Nodes;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Actions.Gates;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Timing;
using EvoCompanion.Modules.Tcu;
using EvoCompanion.Modules.Tcu.Logic;
using EvoCompanion.Telemetry.Mock;
using EvoCompanion.Telemetry.Mock.Scenarios;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvoCompanion.Modules.Tcu.Tests;

public sealed class ClosedLoopLapTests
{
    private sealed class NoOpWriter : ISettingsWriter
    {
        public void SetCarValue(string section, string key, JsonNode? value) { }
    }

    [Fact]
    public void LapScenario_SportMode_ZeroMidCornerUpshiftsExceptLimiterAndZeroRapidOppositePairs()
    {
        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diag = new DiagnosticsHub(clock);
        var globalModules = new JsonObject
        {
            ["tcu"] = new JsonObject { ["mode"] = "Sport" }
        };
        var settingsView = new LayeredSettingsView(() => globalModules, () => null);

        var mockSource = new MockTelemetrySource(new LapScenario(), seed: 42);
        var loopback = new MockGameLoopbackEmitter(mockSource.Drivetrain.ApplyCommand);
        loopback.BindVJoyButton(1, 1, new MockGameCommand(MockGameCommandKind.ShiftUp));
        loopback.BindVJoyButton(1, 2, new MockGameCommand(MockGameCommandKind.ShiftDown));

        var bindings = new Dictionary<string, OutputBinding>
        {
            [ShiftExecutor.ActionShiftUp] = new VJoyButtonOutput(1, 1),
            [ShiftExecutor.ActionShiftDown] = new VJoyButtonOutput(1, 2)
        };
        var defs = new Dictionary<string, LogicalActionDef>
        {
            [ShiftExecutor.ActionShiftUp] = new(ShiftExecutor.ActionShiftUp, "Shift Up", ActionKind.Pulse, 40),
            [ShiftExecutor.ActionShiftDown] = new(ShiftExecutor.ActionShiftDown, "Shift Down", ActionKind.Pulse, 40)
        };

        var dispatcher = new ActionDispatcher(
            clock,
            loopback,
            [new MasterEnableGate(true), new KillSwitchGate(), new GameLiveGate(hub)],
            bindings,
            defs);

        var shiftEvents = new List<(double Time, string ActionId, float LatG, ShiftDecisionReason Reason)>();
        dispatcher.FeedbackProduced += fb =>
        {
            if (fb.Result == ActionResult.Sent)
            {
                diag.TryGet<TcuDiagnostics>(TcuModule.ModuleId, out var d);
                shiftEvents.Add((fb.Timestamp, fb.ActionId, hub.Latest.LatG, d?.LastDecision.Reason ?? ShiftDecisionReason.None));
            }
        };

        var host = new ModuleHost(
            clock,
            hub,
            id => new ActionSinkForModule(id, dispatcher),
            diag,
            settingsView,
            new NoOpWriter(),
            NullLoggerFactory.Instance);

        host.Add(new TcuModule());
        host.StartAll();

        const double moduleDt = 1.0 / 100.0;
        for (var i = 0; i < 6000; i++) // full 60 s lap
        {
            for (var sub = 0; sub < 3; sub++)
            {
                mockSource.Step(moduleDt / 3.0, hub);
            }

            clock.Advance(moduleDt);
            host.Tick();
            dispatcher.Pump();
        }

        Assert.Contains(shiftEvents, e => e.ActionId == ShiftExecutor.ActionShiftUp);
        Assert.Contains(shiftEvents, e => e.ActionId == ShiftExecutor.ActionShiftDown);

        // Zero upshifts while |LatG| >= 0.35 except LimiterGuard
        foreach (var ev in shiftEvents)
        {
            if (ev.ActionId == ShiftExecutor.ActionShiftUp && Math.Abs(ev.LatG) >= 0.35f)
            {
                Assert.Equal(ShiftDecisionReason.LimiterGuard, ev.Reason);
            }
        }

        // Zero opposite-direction shift pairs within 1.0 s
        for (var i = 1; i < shiftEvents.Count; i++)
        {
            var prev = shiftEvents[i - 1];
            var cur = shiftEvents[i];
            if (prev.ActionId != cur.ActionId)
            {
                Assert.True(cur.Time - prev.Time >= 1.0,
                    $"Opposite shift pair within 1.0s: {prev.ActionId} ({prev.Reason}) at {prev.Time:F2}s then {cur.ActionId} ({cur.Reason}) at {cur.Time:F2}s");
            }
        }
    }
}
