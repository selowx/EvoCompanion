using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Tests.Fakes;
using EvoCompanion.Core.Timing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvoCompanion.Core.Tests.Modules;

public sealed class ModuleHostTests
{
    private static (ModuleHost Host, ManualClock Clock, TelemetryHub Hub, DiagnosticsHub Diag, FakeSettingsView Settings, Dictionary<string, FakeActionSink> Sinks) CreateHost()
    {
        var clock = new ManualClock(1.0);
        var hub = new TelemetryHub();
        var diag = new DiagnosticsHub(clock);
        var settings = new FakeSettingsView();
        var writer = new FakeSettingsWriter();
        var sinks = new Dictionary<string, FakeActionSink>(StringComparer.Ordinal);

        var host = new ModuleHost(
            clock,
            hub,
            id =>
            {
                var s = new FakeActionSink();
                sinks[id] = s;
                return s;
            },
            diag,
            settings,
            writer,
            NullLoggerFactory.Instance);

        return (host, clock, hub, diag, settings, sinks);
    }

    [Fact]
    public void Tick_CallsModulesInRegistrationOrder_WithAccurateDt()
    {
        var (host, clock, _, _, _, _) = CreateHost();
        var order = new List<string>();
        var m1 = new FakeModule("alpha") { OnTickCallback = _ => order.Add("alpha") };
        var m2 = new FakeModule("beta") { OnTickCallback = _ => order.Add("beta") };

        host.Add(m1);
        host.Add(m2);
        host.StartAll();

        host.Tick();
        clock.Advance(0.01);
        host.Tick();
        clock.Advance(0.02);
        host.Tick();

        Assert.Equal(["alpha", "beta", "alpha", "beta", "alpha", "beta"], order);
        Assert.Equal([0.0, 0.01, 0.02], m1.Dts.Select(d => Math.Round(d, 4)));
    }

    [Fact]
    public void Tick_FiltersInputsAndFeedbackPerModule_AndHighRateOnlyWhenRequested()
    {
        var (host, _, hub, _, _, _) = CreateHost();
        var m1 = new FakeModule("m1", r =>
        {
            r.DeclareInput(new LogicalInputDef("m1.btn", "Btn", InputKind.Button));
            r.DeclareAction(new LogicalActionDef("m1.act", "Act", ActionKind.Pulse));
            r.RequestHighRateSamples();
        });
        var m2 = new FakeModule("m2", r =>
        {
            r.DeclareInput(new LogicalInputDef("m2.btn", "Btn", InputKind.Button));
            r.DeclareAction(new LogicalActionDef("m2.act", "Act", ActionKind.Pulse));
        });

        host.Add(m1);
        host.Add(m2);
        host.StartAll();

        var sample = new HighRateSample(1.0, 1, 0.5f, 0.1f, 0f, 1f, 100f, 0f);
        hub.PushHighRate(in sample);
        host.EnqueueInput(new LogicalInputEvent("m1.btn", LogicalInputEventType.Pressed, 1f, 1.0));
        host.EnqueueInput(new LogicalInputEvent("m2.btn", LogicalInputEventType.Pressed, 1f, 1.0));
        host.EnqueueFeedback(new ActionFeedback(1, "m1.act", ActionResult.Sent, string.Empty, 1.0));
        host.EnqueueFeedback(new ActionFeedback(2, "m2.act", ActionResult.Dropped, "Test", 1.0));

        host.Tick();

        Assert.Single(m1.ReceivedInputs[0]);
        Assert.Equal("m1.btn", m1.ReceivedInputs[0][0].Id);
        Assert.Single(m2.ReceivedInputs[0]);
        Assert.Equal("m2.btn", m2.ReceivedInputs[0][0].Id);

        Assert.Single(m1.ReceivedFeedback[0]);
        Assert.Equal("m1.act", m1.ReceivedFeedback[0][0].ActionId);
        Assert.Single(m2.ReceivedFeedback[0]);
        Assert.Equal("m2.act", m2.ReceivedFeedback[0][0].ActionId);

        Assert.Equal(1, m1.HighRateCounts[0]);
        Assert.Equal(0, m2.HighRateCounts[0]);
    }

    [Fact]
    public void Tick_DeliversSessionAndSettingsCallbacksBeforeOnTick()
    {
        var (host, _, hub, _, settings, _) = CreateHost();
        var m = new FakeModule("tcu");
        host.Add(m);
        host.StartAll();
        m.CallLog.Clear();

        hub.PublishSession(new SessionInfo("gt3", "GT3", "monza", 8500, 6, 540));
        settings.BumpVersion();
        host.Tick();

        Assert.Equal(["Session:gt3", "Settings", "Tick"], m.CallLog);
    }

    [Fact]
    public void Tick_FaultIsolation_ThreeThrowsInTenSecondsFaultsModuleAndReleasesAll()
    {
        var (host, clock, _, diag, _, sinks) = CreateHost();
        var bad = new FakeModule("bad") { ThrowOnTick = true };
        var good = new FakeModule("good");

        host.Add(bad);
        host.Add(good);
        host.StartAll();

        host.Tick();
        Assert.Equal(ModuleState.Running, host.GetState("bad"));
        clock.Advance(1.0);
        host.Tick();
        Assert.Equal(ModuleState.Running, host.GetState("bad"));
        clock.Advance(1.0);
        host.Tick();

        Assert.Equal(ModuleState.Faulted, host.GetState("bad"));
        Assert.True(bad.Stopped);
        Assert.True(sinks["bad"].ReleaseAllCount >= 1);

        var notifications = new List<NotificationMessage>();
        diag.DrainNotifications(notifications);
        Assert.Contains(notifications, n => n.ModuleId == "bad" && n.Level == NotificationLevel.Error);

        // Next tick should skip bad and still tick good
        var goodTicksBefore = good.Dts.Count;
        clock.Advance(1.0);
        host.Tick();
        Assert.Equal(goodTicksBefore + 1, good.Dts.Count);
        Assert.Equal(3, bad.Dts.Count);
    }

    [Fact]
    public void Add_InvalidOrDuplicateDeclarations_Throws()
    {
        var (host, _, _, _, _, _) = CreateHost();

        var badPrefix = new FakeModule("tcu", r =>
            r.DeclareInput(new LogicalInputDef("other.btn", "Wrong", InputKind.Button)));
        Assert.Throws<ArgumentException>(() => host.Add(badPrefix));

        var badAction = new FakeModule("tcu2", r =>
            r.DeclareAction(new LogicalActionDef("wrong_prefix", "Wrong", ActionKind.Pulse)));
        Assert.Throws<ArgumentException>(() => host.Add(badAction));

        var valid = new FakeModule("ok", r =>
        {
            r.DeclareInput(new LogicalInputDef("ok.btn", "Btn", InputKind.Button));
            r.DeclareInput(new LogicalInputDef("ok.btn", "Dup", InputKind.Button));
        });
        Assert.Throws<InvalidOperationException>(() => host.Add(valid));
    }
}
