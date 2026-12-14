using System.IO;
using EvoCompanion.App.Logging;
using EvoCompanion.App.Services;
using EvoCompanion.App.Timing;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Modules;
using EvoCompanion.UI.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace EvoCompanion.App;

public sealed class Bootstrapper : IDisposable
{
    public const string SingleInstanceMutexName = @"Global\EvoCompanion_SingleInstance_Mutex";

    private readonly Mutex _mutex;
    private readonly IHost _host;
    private bool _disposed;

    private Bootstrapper(
        Mutex mutex,
        IHost host,
        InMemoryLogSink logSink,
        JsonConfigStore configStore,
        ProfileManager profileManager,
        LayeredSettingsView layeredSettings,
        TelemetryHub telemetryHub,
        DiagnosticsHub diagnosticsHub,
        TelemetryService telemetryService,
        DispatcherService dispatcherService,
        InputService inputService,
        ModuleHost moduleHost,
        ModuleThreadService moduleThreadService,
        ShutdownGuard shutdownGuard,
        ModuleUiContext uiContext,
        IReadOnlyList<IModuleUiFactory> uiFactories,
        AppSettings appSettings,
        BindingsFile bindings)
    {
        _mutex = mutex;
        _host = host;
        LogSink = logSink;
        ConfigStore = configStore;
        ProfileManager = profileManager;
        LayeredSettings = layeredSettings;
        TelemetryHub = telemetryHub;
        DiagnosticsHub = diagnosticsHub;
        TelemetryService = telemetryService;
        DispatcherService = dispatcherService;
        InputService = inputService;
        ModuleHost = moduleHost;
        ModuleThreadService = moduleThreadService;
        ShutdownGuard = shutdownGuard;
        UiContext = uiContext;
        UiFactories = uiFactories;
        AppSettings = appSettings;
        Bindings = bindings;
    }

    public InMemoryLogSink LogSink { get; }
    public JsonConfigStore ConfigStore { get; }
    public ProfileManager ProfileManager { get; }
    public LayeredSettingsView LayeredSettings { get; }
    public TelemetryHub TelemetryHub { get; }
    public DiagnosticsHub DiagnosticsHub { get; }
    public TelemetryService TelemetryService { get; }
    public DispatcherService DispatcherService { get; }
    public InputService InputService { get; }
    public ModuleHost ModuleHost { get; }
    public ModuleThreadService ModuleThreadService { get; }
    public ShutdownGuard ShutdownGuard { get; }
    public ModuleUiContext UiContext { get; }
    public IReadOnlyList<IModuleUiFactory> UiFactories { get; }
    public AppSettings AppSettings { get; private set; }
    public BindingsFile Bindings { get; private set; }

    public IReadOnlyList<LogicalInputDef> CoreInputs { get; } =
    [
        new LogicalInputDef(DispatcherService.KillSwitchInputId, "Kill Switch (Toggle)", InputKind.Button),
        new LogicalInputDef(DispatcherService.MasterToggleInputId, "Master Enable (Toggle)", InputKind.Button)
    ];

    public static Bootstrapper? TryCreate()
    {
        var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return null;
        }

        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "EvoCompanion");
        var logDir = Path.Combine(appDataDir, "logs");
        Directory.CreateDirectory(logDir);

        var logSink = new InMemoryLogSink();
        var serilogLogger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(logDir, "evocompanion-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14)
            .WriteTo.Sink(logSink)
            .CreateLogger();

        var host = Host.CreateDefaultBuilder()
            .UseSerilog(serilogLogger, dispose: true)
            .Build();

        var loggerFactory = host.Services.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger<Bootstrapper>();

        var configStore = new JsonConfigStore(appDataDir, loggerFactory.CreateLogger<JsonConfigStore>());
        var appSettings = configStore.Load<AppSettings>("settings.json").Sanitize(logger);
        var bindings = configStore.Load<BindingsFile>("bindings.json");

        var clock = new MonotonicClock();
        var telemetryHub = new TelemetryHub();
        var diagnosticsHub = new DiagnosticsHub(clock);
        var profileManager = new ProfileManager(configStore, TimeSpan.FromSeconds(1), loggerFactory.CreateLogger<ProfileManager>());

        Bootstrapper? bootstrapperRef = null;
        var layeredSettings = new LayeredSettingsView(
            () => bootstrapperRef?.AppSettings.Modules ?? appSettings.Modules,
            () => profileManager.CurrentProfile?.Modules,
            loggerFactory.CreateLogger<LayeredSettingsView>());

        profileManager.CarSettingsMutated += layeredSettings.Invalidate;

        var telemetryService = new TelemetryService(telemetryHub, clock, loggerFactory);

        var catalog = ModuleCatalog.CreateDefault();
        var modules = new List<IModule>();
        var uiFactories = new List<IModuleUiFactory>();
        var actionDefs = new Dictionary<string, LogicalActionDef>(StringComparer.Ordinal);
        var gi = new HashSet<string>(StringComparer.Ordinal);
        var ga = new HashSet<string>(StringComparer.Ordinal);
        var gs = new HashSet<string>(StringComparer.Ordinal);

        foreach (var reg in catalog.Registrations)
        {
            var mod = reg.CreateModule();
            modules.Add(mod);
            uiFactories.Add(reg.CreateUiFactory());

            var probeReg = new ModuleRegistrar(mod.Descriptor.Id, gi, ga, gs);
            mod.Register(probeReg);
            foreach (var a in probeReg.Actions)
            {
                actionDefs[a.Id] = a;
            }
        }

        var dispatcherService = new DispatcherService(
            clock,
            telemetryHub,
            telemetryService.GetGameProcessIds,
            appSettings,
            bindings,
            actionDefs,
            loggerFactory.CreateLogger<DispatcherService>());

        ModuleHost? moduleHostRef = null;
        var inputService = new InputService(
            bindings,
            ev =>
            {
                if (ev.Id.StartsWith("core.", StringComparison.Ordinal))
                {
                    dispatcherService.HandleCoreInput(in ev);
                }
                else
                {
                    moduleHostRef?.EnqueueInput(ev);
                }
            },
            (pt, pressed) => dispatcherService.Dispatcher.EnqueuePassthrough(pt, pressed),
            loggerFactory,
            clock);

        // Subscribe BEFORE constructing ModuleHost so the new car profile is loaded and layeredSettings
        // is invalidated before ModuleHost queues OnSessionChanged for modules (eliminates car-switch race).
        telemetryHub.SessionChanged += session =>
        {
            profileManager.LoadOrCreate(session.CarId);
            layeredSettings.Invalidate();
            moduleHostRef?.NotifySettingsChanged();
        };

        var moduleHost = new ModuleHost(
            clock,
            telemetryHub,
            moduleId => new ActionSinkForModule(moduleId, dispatcherService.Dispatcher),
            diagnosticsHub,
            layeredSettings,
            profileManager,
            loggerFactory,
            inputService.InputState);
        moduleHostRef = moduleHost;

        foreach (var mod in modules)
        {
            var enabled = !appSettings.EnabledModules.TryGetValue(mod.Descriptor.Id, out var isEnabled) || isEnabled;
            moduleHost.Add(mod, enabled);
        }

        dispatcherService.Dispatcher.FeedbackProduced += moduleHost.EnqueueFeedback;

        var moduleThreadService = new ModuleThreadService(moduleHost, clock, appSettings.TickHz);
        var shutdownGuard = new ShutdownGuard(
            dispatcherService.ReleaseAll,
            profileManager.Flush,
            loggerFactory.CreateLogger<ShutdownGuard>());

        var uiContext = new ModuleUiContext(
            diagnosticsHub,
            () => telemetryHub.CurrentSession,
            () => bootstrapperRef?.AppSettings ?? appSettings,
            (section, obj) =>
            {
                if (bootstrapperRef is not null)
                {
                    bootstrapperRef.SaveGlobalModuleSection(section, obj);
                }
            },
            profileManager,
            layeredSettings);

        bootstrapperRef = new Bootstrapper(
            mutex,
            host,
            logSink,
            configStore,
            profileManager,
            layeredSettings,
            telemetryHub,
            diagnosticsHub,
            telemetryService,
            dispatcherService,
            inputService,
            moduleHost,
            moduleThreadService,
            shutdownGuard,
            uiContext,
            uiFactories,
            appSettings,
            bindings);

        logger.LogInformation("EvoCompanion bootstrapped (TickHz={Hz}, Source={Src}).", appSettings.TickHz, appSettings.TelemetrySource);
        return bootstrapperRef;
    }

    public void Start()
    {
        DispatcherService.Start();
        InputService.Start();
        ModuleThreadService.Start();
        TelemetryService.Start(AppSettings);
    }

    public void UpdateAppSettings(AppSettings updated, bool restartTelemetry = false)
    {
        AppSettings = updated.Sanitize();
        ConfigStore.Save("settings.json", AppSettings);
        LayeredSettings.Invalidate();
        ModuleHost.NotifySettingsChanged();

        if (restartTelemetry)
        {
            TelemetryService.Start(AppSettings);
        }
    }

    public void SaveBindings(BindingsFile updated)
    {
        Bindings = updated;
        ConfigStore.Save("bindings.json", Bindings);
        InputService.UpdateBindings(Bindings);
        DispatcherService.UpdateBindings(Bindings);
    }

    private void SaveGlobalModuleSection(string section, System.Text.Json.Nodes.JsonObject sectionObj)
    {
        AppSettings.Modules[section] = sectionObj.DeepClone();
        ConfigStore.Save("settings.json", AppSettings);
        LayeredSettings.Invalidate();
        ModuleHost.NotifySettingsChanged();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        TelemetryService.Dispose();
        ModuleThreadService.Dispose();
        InputService.Dispose();
        DispatcherService.Dispose();
        ModuleHost.Dispose();
        ProfileManager.Dispose();
        ShutdownGuard.Dispose();
        _host.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
