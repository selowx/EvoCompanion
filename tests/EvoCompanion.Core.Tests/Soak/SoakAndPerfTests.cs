using System.Diagnostics;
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
using EvoCompanion.Telemetry.Mock.Scenarios;
using Microsoft.Extensions.Logging;
using Xunit;

namespace EvoCompanion.Core.Tests.Soak;

public sealed class SoakAndPerfTests
{
    [Fact]
    [Trait("Category", "Soak")]
    public void TenVirtualHours_LapScenarioAllThreeModules_ZeroFaultsBoundedQueueAndStableMemory()
    {
        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diagHub = new DiagnosticsHub(clock);
        var settingsView = new LayeredSettingsView(() => new JsonObject(), () => null);
        var errorCounter = new ErrorCountingLoggerFactory();

        var source = new MockTelemetrySource(new LapScenario());
        var loopback = new MockGameLoopbackEmitter(source.Drivetrain.ApplyCommand);
        var outputBindings = ConfigureBindings(loopback);

        var modules = new IModule[]
        {
            new TcuModule(),
            new BlinkerModule(),
            new FfbModule()
        };

        var actionDefs = CollectActionDefs(modules);
        var gates = new IActionGate[]
        {
            new MasterEnableGate(true),
            new KillSwitchGate(),
            new GameLiveGate(hub)
        };

        using var dispatcher = new ActionDispatcher(clock, loopback, gates, outputBindings, actionDefs);
        using var host = new ModuleHost(
            clock,
            hub,
            id => new ActionSinkForModule(id, dispatcher),
            diagHub,
            settingsView,
            new NoOpSettingsWriter(),
            errorCounter);

        foreach (var m in modules)
        {
            host.Add(m);
        }

        dispatcher.FeedbackProduced += host.EnqueueFeedback;
        host.StartAll();

        // 10 virtual hours = 36,000 s at 60 Hz module tick (2,160,000 ticks) with 3 physics substeps (180 Hz)
        const double moduleDt = 1.0 / 60.0;
        const int physicsSubsteps = 3;
        const double physicsDt = moduleDt / physicsSubsteps;
        const int ticksPerHour = 3600 * 60;
        const int totalHours = 10;

        long memHour1 = 0;
        var maxPendingQueue = 0;

        for (var hour = 1; hour <= totalHours; hour++)
        {
            for (var step = 0; step < ticksPerHour; step++)
            {
                for (var sub = 0; sub < physicsSubsteps; sub++)
                {
                    source.Step(physicsDt, hub);
                }

                clock.Advance(moduleDt);
                host.Tick();

                var pending = dispatcher.PendingQueueCount;
                if (pending > maxPendingQueue)
                {
                    maxPendingQueue = pending;
                }

                Assert.True(pending <= 64, $"Dispatcher queue exceeded 64 (was {pending}) at t={clock.Now:F1}s.");
                dispatcher.Pump();
            }

            if (hour == 1)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                memHour1 = GC.GetTotalMemory(forceFullCollection: true);
            }
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var memHour10 = GC.GetTotalMemory(forceFullCollection: true);
        var growthBytes = memHour10 - memHour1;

        Assert.Equal(ModuleState.Running, host.GetState(TcuModule.ModuleId));
        Assert.Equal(ModuleState.Running, host.GetState(BlinkerModule.ModuleId));
        Assert.Equal(ModuleState.Running, host.GetState(FfbModule.ModuleId));
        Assert.Equal(0, errorCounter.ErrorOrExceptionCount);
        Assert.True(maxPendingQueue <= 64, $"Max pending queue was {maxPendingQueue}.");
        Assert.True(
            growthBytes < 5L * 1024L * 1024L,
            $"Managed memory grew by {growthBytes / (1024.0 * 1024.0):F2} MB between hour 1 and hour 10 (limit 5 MB).");

        host.StopAll();
    }

    [Fact]
    [Trait("Category", "Manual")]
    public void Perf_ModuleHostTickThreeModules_Under03msAvgAnd1msP99()
    {
        var clock = new ManualClock(0.0);
        var hub = new TelemetryHub();
        var diagHub = new DiagnosticsHub(clock);
        var settingsView = new LayeredSettingsView(() => new JsonObject(), () => null);
        var errorCounter = new ErrorCountingLoggerFactory();

        var source = new MockTelemetrySource(new LapScenario());
        var loopback = new MockGameLoopbackEmitter(source.Drivetrain.ApplyCommand);
        var outputBindings = ConfigureBindings(loopback);

        var modules = new IModule[]
        {
            new TcuModule(),
            new BlinkerModule(),
            new FfbModule()
        };

        var actionDefs = CollectActionDefs(modules);
        var gates = new IActionGate[]
        {
            new MasterEnableGate(true),
            new KillSwitchGate(),
            new GameLiveGate(hub)
        };

        using var dispatcher = new ActionDispatcher(clock, loopback, gates, outputBindings, actionDefs);
        using var host = new ModuleHost(
            clock,
            hub,
            id => new ActionSinkForModule(id, dispatcher),
            diagHub,
            settingsView,
            new NoOpSettingsWriter(),
            errorCounter);

        foreach (var m in modules)
        {
            host.Add(m);
        }

        host.StartAll();

        const double moduleDt = 1.0 / 120.0;
        const int physicsSubsteps = 3;
        const double physicsDt = moduleDt / physicsSubsteps;

        // Warm up JIT
        for (var i = 0; i < 600; i++)
        {
            for (var sub = 0; sub < physicsSubsteps; sub++)
            {
                source.Step(physicsDt, hub);
            }

            clock.Advance(moduleDt);
            host.Tick();
            dispatcher.Pump();
        }

        const int measuredTicks = 5000;
        var durationsMs = new double[measuredTicks];
        var sw = new Stopwatch();
        var sumMs = 0.0;

        for (var i = 0; i < measuredTicks; i++)
        {
            for (var sub = 0; sub < physicsSubsteps; sub++)
            {
                source.Step(physicsDt, hub);
            }

            clock.Advance(moduleDt);

            sw.Restart();
            host.Tick();
            sw.Stop();

            var ms = sw.Elapsed.TotalMilliseconds;
            durationsMs[i] = ms;
            sumMs += ms;

            dispatcher.Pump();
        }

        Array.Sort(durationsMs);
        var avgMs = sumMs / measuredTicks;
        var p99Ms = durationsMs[(int)(measuredTicks * 0.99)];

        Assert.True(avgMs < 0.3, $"Average ModuleHost.Tick was {avgMs:F4} ms (limit 0.3 ms).");
        Assert.True(p99Ms < 1.0, $"P99 ModuleHost.Tick was {p99Ms:F4} ms (limit 1.0 ms).");

        host.StopAll();
    }

    private static Dictionary<string, OutputBinding> ConfigureBindings(MockGameLoopbackEmitter loopback)
    {
        var bindings = new Dictionary<string, OutputBinding>(StringComparer.Ordinal)
        {
            ["tcu.shift_up"] = new VJoyButtonOutput(1, 1),
            ["tcu.shift_down"] = new VJoyButtonOutput(1, 2),
            ["blinker.cancel_left"] = new VJoyButtonOutput(1, 3),
            ["blinker.cancel_right"] = new VJoyButtonOutput(1, 4),
            ["ffb.gain_up"] = new VJoyButtonOutput(1, 5),
            ["ffb.gain_down"] = new VJoyButtonOutput(1, 6)
        };

        loopback.BindVJoyButton(1, 1, new MockGameCommand(MockGameCommandKind.ShiftUp));
        loopback.BindVJoyButton(1, 2, new MockGameCommand(MockGameCommandKind.ShiftDown));
        loopback.BindVJoyButton(1, 3, new MockGameCommand(MockGameCommandKind.IndicatorLeftToggle));
        loopback.BindVJoyButton(1, 4, new MockGameCommand(MockGameCommandKind.IndicatorRightToggle));
        loopback.BindVJoyButton(1, 5, new MockGameCommand(MockGameCommandKind.FfbGainUp));
        loopback.BindVJoyButton(1, 6, new MockGameCommand(MockGameCommandKind.FfbGainDown));

        return bindings;
    }

    private static Dictionary<string, LogicalActionDef> CollectActionDefs(IModule[] modules)
    {
        var defs = new Dictionary<string, LogicalActionDef>(StringComparer.Ordinal);
        var gi = new HashSet<string>(StringComparer.Ordinal);
        var ga = new HashSet<string>(StringComparer.Ordinal);
        var gs = new HashSet<string>(StringComparer.Ordinal);

        foreach (var m in modules)
        {
            var r = new ModuleRegistrar(m.Descriptor.Id, gi, ga, gs);
            m.Register(r);
            foreach (var a in r.Actions)
            {
                defs[a.Id] = a;
            }
        }

        return defs;
    }

    private sealed class NoOpSettingsWriter : ISettingsWriter
    {
        public void SetCarValue(string section, string key, JsonNode? value) { }
    }

    private sealed class ErrorCountingLoggerFactory : ILoggerFactory
    {
        private int _errors;
        public int ErrorOrExceptionCount => Volatile.Read(ref _errors);

        public void AddProvider(ILoggerProvider provider) { }
        public ILogger CreateLogger(string categoryName) => new CountingLogger(this);
        public void Dispose() { }

        private sealed class CountingLogger(ErrorCountingLoggerFactory owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (logLevel >= LogLevel.Error || exception is not null)
                {
                    Interlocked.Increment(ref owner._errors);
                }
            }
        }
    }
}
