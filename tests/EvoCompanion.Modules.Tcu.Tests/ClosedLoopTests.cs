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

public sealed class ClosedLoopTests
{
    private sealed class NoOpWriter : ISettingsWriter
    {
        public void SetCarValue(string section, string key, JsonNode? value) { }
    }

    [Fact]
    public void CruiseScenario_ComfortMode_ReachesAtLeast5thWithNoRapidOppositeShifts()
    {
        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diag = new DiagnosticsHub(clock);
        var settingsView = new LayeredSettingsView(() => new JsonObject(), () => null);

        var mockSource = new MockTelemetrySource(new CruiseScenario(), seed: 42);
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

        var shiftEvents = new List<(double Time, string ActionId)>();
        dispatcher.FeedbackProduced += fb =>
        {
            if (fb.Result == ActionResult.Sent)
            {
                shiftEvents.Add((fb.Timestamp, fb.ActionId));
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
        for (var i = 0; i < 4000; i++) // 40 seconds cruise
        {
            for (var sub = 0; sub < 3; sub++)
            {
                mockSource.Step(moduleDt / 3.0, hub);
            }

            clock.Advance(moduleDt);
            host.Tick();
            dispatcher.Pump();
        }

        Assert.True(mockSource.Drivetrain.SpeedKmh >= 80f, $"Expected speed >= 80 km/h, got {mockSource.Drivetrain.SpeedKmh:F1}");
        Assert.True(mockSource.Drivetrain.Gear >= 5, $"Expected gear >= 5 in Comfort cruise, got {mockSource.Drivetrain.Gear}");

        // Verify no opposite-direction shifts within 1.0 s of each other
        for (var i = 1; i < shiftEvents.Count; i++)
        {
            var prev = shiftEvents[i - 1];
            var cur = shiftEvents[i];
            if (prev.ActionId != cur.ActionId)
            {
                Assert.True(cur.Time - prev.Time >= 1.0,
                    $"Opposite shift hunting detected: {prev.ActionId} at {prev.Time:F2}s then {cur.ActionId} at {cur.Time:F2}s");
            }
        }
    }
}
