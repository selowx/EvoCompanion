using System.Text.Json.Nodes;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Actions.Gates;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Modules;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Timing;
using EvoCompanion.Modules.Blinker;
using EvoCompanion.Modules.Ffb;
using EvoCompanion.Modules.Tcu;
using EvoCompanion.Telemetry.Mock;
using EvoCompanion.Telemetry.Mock.Recording;
using EvoCompanion.Telemetry.Mock.Scenarios;
using Microsoft.Extensions.Logging.Abstractions;

namespace EvoCompanion.DevHost;

internal static class Program
{
    public static int Main(string[] args)
    {
        var opts = DevHostOptions.Parse(args);

        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diagnostics = new DiagnosticsHub(clock);
        var settingsView = new LayeredSettingsView(() => new JsonObject(), () => null);
        var settingsWriter = new NoOpSettingsWriter();

        var isReplay = string.Equals(opts.Source, "replay", StringComparison.OrdinalIgnoreCase);

        MockTelemetrySource? mockSource = null;
        IOutputEmitter emitter;
        var outputBindings = new Dictionary<string, OutputBinding>(StringComparer.Ordinal);

        if (isReplay)
        {
            if (string.IsNullOrWhiteSpace(opts.FilePath) || !File.Exists(opts.FilePath))
            {
                Console.Error.WriteLine($"Replay file not found: '{opts.FilePath}'");
                return 2;
            }

            emitter = new NullEmitter();
        }
        else
        {
            var scenario = ScenarioCatalog.Create(opts.Scenario);
            mockSource = new MockTelemetrySource(scenario);
            var loopback = new MockGameLoopbackEmitter(mockSource.Drivetrain.ApplyCommand);
            ConfigureDefaultLoopbackBindings(loopback, outputBindings);
            emitter = loopback;
        }

        var gates = new IActionGate[]
        {
            new MasterEnableGate(true),
            new KillSwitchGate(),
            new GameLiveGate(hub)
        };

        var modulesToAdd = ResolveModules(opts.Modules);
        var actionDefs = CollectActionDefs(modulesToAdd);
        var dispatcher = new ActionDispatcher(clock, emitter, gates, outputBindings, actionDefs);

        var host = new ModuleHost(
            clock,
            hub,
            moduleId => new ActionSinkForModule(moduleId, dispatcher),
            diagnostics,
            settingsView,
            settingsWriter,
            NullLoggerFactory.Instance);

        foreach (var module in modulesToAdd)
        {
            host.Add(module);
        }

        dispatcher.FeedbackProduced += fb =>
        {
            host.EnqueueFeedback(fb);
            Console.WriteLine($"[action] t={fb.Timestamp:F2}s {fb.ActionId} -> {fb.Result} {(string.IsNullOrEmpty(fb.Reason) ? "" : $"({fb.Reason})")}");
        };

        host.StartAll();

        using var recorder = !string.IsNullOrWhiteSpace(opts.RecordPath)
            ? new TelemetryRecorder(opts.RecordPath)
            : null;

        var nextSummaryAt = 1.0;

        if (isReplay)
        {
            var (session, frames) = ReplayTelemetrySource.LoadTrace(opts.FilePath!);
            hub.PublishSession(session);
            recorder?.WriteHeader(session);

            for (var i = 0; i < frames.Count; i++)
            {
                var frame = frames[i];
                if (frame.Timestamp > clock.Now)
                {
                    clock.Set(frame.Timestamp);
                }

                var hr = new HighRateSample(
                    frame.Timestamp,
                    frame.Sequence,
                    frame.FinalFf,
                    frame.LatG,
                    frame.LongG,
                    frame.VertG,
                    frame.SpeedKmh,
                    frame.Brake);
                hub.PushHighRate(in hr);
                hub.Publish(frame);
                recorder?.WriteFrame(frame);

                host.Tick();
                dispatcher.Pump();

                if (clock.Now >= nextSummaryAt)
                {
                    PrintSummary(clock.Now, frame);
                    nextSummaryAt += 1.0;
                }
            }
        }
        else
        {
            var moduleDt = 1.0 / opts.TickHz;
            var totalSteps = (int)Math.Ceiling(opts.Seconds * opts.TickHz);
            const int physicsSubsteps = 3;
            var physicsDt = moduleDt / physicsSubsteps;
            var headerWritten = false;

            for (var step = 0; step < totalSteps; step++)
            {
                TelemetryFrame latest = TelemetryFrame.Empty;
                for (var sub = 0; sub < physicsSubsteps; sub++)
                {
                    latest = mockSource!.Step(physicsDt, hub);
                    if (!headerWritten && recorder is not null && hub.CurrentSession is { } sess)
                    {
                        recorder.WriteHeader(sess);
                        headerWritten = true;
                    }
                }

                recorder?.WriteFrame(latest);
                clock.Advance(moduleDt);
                host.Tick();
                dispatcher.Pump();

                if (clock.Now >= nextSummaryAt)
                {
                    PrintSummary(clock.Now, latest);
                    nextSummaryAt += 1.0;
                }

                if (!opts.Fast)
                {
                    Thread.Sleep(Math.Max(1, (int)(moduleDt * 1000.0)));
                }
            }
        }

        host.StopAll();
        dispatcher.Dispose();
        emitter.Dispose();
        return 0;
    }

    private static Dictionary<string, LogicalActionDef> CollectActionDefs(List<IModule> modules)
    {
        var defs = new Dictionary<string, LogicalActionDef>(StringComparer.Ordinal);
        var gi = new HashSet<string>(StringComparer.Ordinal);
        var ga = new HashSet<string>(StringComparer.Ordinal);
        var gs = new HashSet<string>(StringComparer.Ordinal);

        foreach (var module in modules)
        {
            var r = new ModuleRegistrar(module.Descriptor.Id, gi, ga, gs);
            module.Register(r);
            foreach (var a in r.Actions)
            {
                defs[a.Id] = a;
            }
        }

        return defs;
    }

    private static List<IModule> ResolveModules(List<string> names)
    {
        var list = new List<IModule>();
        foreach (var raw in names)
        {
            var key = raw.Trim().ToLowerInvariant();
            switch (key)
            {
                case "echo":
                    list.Add(new EchoModule());
                    break;
                case "tcu":
                    list.Add(new TcuModule());
                    break;
                case "blinker":
                    list.Add(new BlinkerModule());
                    break;
                case "ffb":
                    list.Add(new FfbModule());
                    break;
                default:
                    Console.WriteLine($"[devhost] Unknown module '{raw}' (not yet registered).");
                    break;
            }
        }

        if (list.Count == 0)
        {
            list.Add(new EchoModule());
        }

        return list;
    }

    private static void ConfigureDefaultLoopbackBindings(
        MockGameLoopbackEmitter loopback,
        Dictionary<string, OutputBinding> outputBindings)
    {
        var shiftUp = new VJoyButtonOutput(1, 1);
        var shiftDown = new VJoyButtonOutput(1, 2);
        var cancelLeft = new VJoyButtonOutput(1, 3);
        var cancelRight = new VJoyButtonOutput(1, 4);
        var ffbUp = new VJoyButtonOutput(1, 5);
        var ffbDown = new VJoyButtonOutput(1, 6);

        outputBindings["tcu.shift_up"] = shiftUp;
        outputBindings["tcu.shift_down"] = shiftDown;
        outputBindings["blinker.cancel_left"] = cancelLeft;
        outputBindings["blinker.cancel_right"] = cancelRight;
        outputBindings["ffb.gain_up"] = ffbUp;
        outputBindings["ffb.gain_down"] = ffbDown;

        loopback.BindVJoyButton(1, 1, new MockGameCommand(MockGameCommandKind.ShiftUp));
        loopback.BindVJoyButton(1, 2, new MockGameCommand(MockGameCommandKind.ShiftDown));
        loopback.BindVJoyButton(1, 3, new MockGameCommand(MockGameCommandKind.IndicatorLeftToggle));
        loopback.BindVJoyButton(1, 4, new MockGameCommand(MockGameCommandKind.IndicatorRightToggle));
        loopback.BindVJoyButton(1, 5, new MockGameCommand(MockGameCommandKind.FfbGainUp));
        loopback.BindVJoyButton(1, 6, new MockGameCommand(MockGameCommandKind.FfbGainDown));
    }

    private static void PrintSummary(double t, TelemetryFrame f)
    {
        Console.WriteLine(
            $"t={t:F1}s | G={f.Gear} | RPM={f.Rpm:F0}/{f.MaxRpm:F0} | Spd={f.SpeedKmh:F1} km/h | Thr={f.Throttle:F2} Brk={f.Brake:F2} | LatG={f.LatG:F2} | FF={f.FinalFf:F2}");
    }

    private sealed class NoOpSettingsWriter : ISettingsWriter
    {
        public void SetCarValue(string section, string key, JsonNode? value)
        {
        }
    }
}
