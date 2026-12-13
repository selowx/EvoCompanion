using System.Collections.Concurrent;
using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Telemetry;
using EvoCompanion.Core.Timing;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.Core.Modules;

public sealed class ModuleHost : IDisposable
{
    public const int FaultLimit = 3;
    public const double FaultWindowSeconds = 10.0;

    private static readonly IReadOnlyList<HighRateSample> EmptyHighRate = Array.Empty<HighRateSample>();
    private static readonly IInputState EmptyState = new NullInputState();

    private readonly IClock _clock;
    private readonly TelemetryHub _hub;
    private readonly Func<string, IActionSink> _actionSinkFactory;
    private readonly DiagnosticsHub _diagnostics;
    private readonly ISettingsView _settingsView;
    private readonly ISettingsWriter _settingsWriter;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IInputState _inputState;

    private readonly List<ModuleEntry> _entries = [];
    private readonly Dictionary<string, ModuleEntry> _entriesById = new(StringComparer.Ordinal);
    private readonly HashSet<string> _globalInputIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _globalActionIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _globalSettingsSections = new(StringComparer.Ordinal);
    private readonly List<LogicalInputDef> _allInputs = [];
    private readonly List<LogicalActionDef> _allActions = [];

    private readonly ConcurrentQueue<LogicalInputEvent> _inputQueue = new();
    private readonly ConcurrentQueue<ActionFeedback> _feedbackQueue = new();

    private readonly List<HighRateSample> _highRateBuffer = new(256);
    private readonly List<LogicalInputEvent> _tickInputsBuffer = new(64);
    private readonly List<ActionFeedback> _tickFeedbackBuffer = new(64);

    private SessionInfo? _pendingSession;
    private SessionInfo? _activeSession;
    private int _settingsChangedFlag;
    private int _lastSettingsVersion;
    private double _lastTickTime;
    private bool _hasTicked;
    private bool _started;

    public ModuleHost(
        IClock clock,
        TelemetryHub hub,
        Func<string, IActionSink> actionSinkFactory,
        DiagnosticsHub diagnostics,
        ISettingsView settingsView,
        ISettingsWriter settingsWriter,
        ILoggerFactory loggerFactory,
        IInputState? inputState = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _actionSinkFactory = actionSinkFactory ?? throw new ArgumentNullException(nameof(actionSinkFactory));
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _settingsView = settingsView ?? throw new ArgumentNullException(nameof(settingsView));
        _settingsWriter = settingsWriter ?? throw new ArgumentNullException(nameof(settingsWriter));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _inputState = inputState ?? EmptyState;

        _lastSettingsVersion = _settingsView.Version;
        _hub.SessionChanged += OnHubSessionChanged;
    }

    public IReadOnlyList<LogicalInputDef> DeclaredInputs => _allInputs;
    public IReadOnlyList<LogicalActionDef> DeclaredActions => _allActions;

    public void Add(IModule module, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(module);
        var id = module.Descriptor.Id;
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Module id must not be empty.", nameof(module));
        }

        if (_entriesById.ContainsKey(id))
        {
            throw new InvalidOperationException($"Duplicate module id '{id}'.");
        }

        var registrar = new ModuleRegistrar(id, _globalInputIds, _globalActionIds, _globalSettingsSections);
        module.Register(registrar);

        var sink = _actionSinkFactory(id);
        var logger = _loggerFactory.CreateLogger($"EvoCompanion.Module.{id}");
        var ctx = new ModuleContext(sink, _diagnostics.CreateSink(id), _settingsView, _settingsWriter, logger);

        var entry = new ModuleEntry(module, registrar, ctx, logger, enabled);
        _entries.Add(entry);
        _entriesById[id] = entry;

        for (var i = 0; i < registrar.Inputs.Count; i++)
        {
            _allInputs.Add(registrar.Inputs[i]);
        }

        for (var i = 0; i < registrar.Actions.Count; i++)
        {
            _allActions.Add(registrar.Actions[i]);
        }
    }

    public ModuleState GetState(string moduleId)
    {
        return _entriesById.TryGetValue(moduleId, out var entry) ? entry.State : ModuleState.Stopped;
    }

    public void SetEnabled(string moduleId, bool enabled)
    {
        if (!_entriesById.TryGetValue(moduleId, out var entry))
        {
            return;
        }

        if (entry.Enabled == enabled)
        {
            return;
        }

        entry.Enabled = enabled;
        if (!enabled)
        {
            if (entry.State == ModuleState.Running)
            {
                SafeStop(entry);
            }

            entry.State = ModuleState.Disabled;
        }
        else
        {
            entry.State = ModuleState.Stopped;
            if (_started)
            {
                StartEntry(entry);
            }
        }
    }

    public void StartAll()
    {
        _started = true;
        if (_hub.CurrentSession is { } current)
        {
            Volatile.Write(ref _pendingSession, current);
        }

        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (!entry.Enabled)
            {
                entry.State = ModuleState.Disabled;
                continue;
            }

            StartEntry(entry);
        }
    }

    public void StopAll()
    {
        _started = false;
        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            var entry = _entries[i];
            if (entry.State == ModuleState.Running)
            {
                SafeStop(entry);
                entry.State = ModuleState.Stopped;
            }
        }
    }

    public void EnqueueInput(LogicalInputEvent ev)
    {
        _inputQueue.Enqueue(ev);
    }

    public void EnqueueFeedback(ActionFeedback feedback)
    {
        _feedbackQueue.Enqueue(feedback);
    }

    public void NotifySettingsChanged()
    {
        Volatile.Write(ref _settingsChangedFlag, 1);
    }

    public void Tick()
    {
        var now = _clock.Now;
        var dt = _hasTicked ? Math.Max(0.0, now - _lastTickTime) : 0.0;
        _lastTickTime = now;
        _hasTicked = true;

        var frame = _hub.Latest;

        _highRateBuffer.Clear();
        _hub.DrainHighRate(_highRateBuffer);

        _tickInputsBuffer.Clear();
        while (_inputQueue.TryDequeue(out var inp))
        {
            _tickInputsBuffer.Add(inp);
        }

        _tickFeedbackBuffer.Clear();
        while (_feedbackQueue.TryDequeue(out var fb))
        {
            _tickFeedbackBuffer.Add(fb);
        }

        var sessionUpdate = Interlocked.Exchange(ref _pendingSession, null);
        if (sessionUpdate is not null)
        {
            _activeSession = sessionUpdate;
        }

        var settingsChanged = Interlocked.Exchange(ref _settingsChangedFlag, 0) != 0;
        var currentVersion = _settingsView.Version;
        if (currentVersion != _lastSettingsVersion)
        {
            _lastSettingsVersion = currentVersion;
            settingsChanged = true;
        }

        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (entry.State != ModuleState.Running)
            {
                continue;
            }

            if (sessionUpdate is not null)
            {
                InvokeSafe(entry, now, static (m, s) => m.OnSessionChanged(s), sessionUpdate);
                if (entry.State != ModuleState.Running)
                {
                    continue;
                }
            }

            if (settingsChanged)
            {
                InvokeSafe(entry, now, static m => m.OnSettingsChanged());
                if (entry.State != ModuleState.Running)
                {
                    continue;
                }
            }

            entry.InputBuffer.Clear();
            for (var k = 0; k < _tickInputsBuffer.Count; k++)
            {
                var ev = _tickInputsBuffer[k];
                if (entry.OwnedInputs.Contains(ev.Id))
                {
                    entry.InputBuffer.Add(ev);
                }
            }

            entry.FeedbackBuffer.Clear();
            for (var k = 0; k < _tickFeedbackBuffer.Count; k++)
            {
                var fb = _tickFeedbackBuffer[k];
                if (fb.ActionId.StartsWith(entry.ActionPrefix, StringComparison.Ordinal))
                {
                    entry.FeedbackBuffer.Add(fb);
                }
            }

            var tickCtx = new TickContext
            {
                Time = now,
                Dt = dt,
                Frame = frame,
                Session = _activeSession,
                Inputs = entry.InputBuffer,
                InputState = _inputState,
                HighRate = entry.HighRateRequested ? _highRateBuffer : EmptyHighRate,
                Feedback = entry.FeedbackBuffer
            };

            try
            {
                entry.Module.OnTick(in tickCtx);
            }
            catch (Exception ex)
            {
                HandleFault(entry, now, ex);
            }
        }
    }

    public void Dispose()
    {
        _hub.SessionChanged -= OnHubSessionChanged;
        StopAll();
    }

    private void OnHubSessionChanged(SessionInfo session)
    {
        Volatile.Write(ref _pendingSession, session);
    }

    private void StartEntry(ModuleEntry entry)
    {
        entry.State = ModuleState.Running;
        try
        {
            entry.Module.Start(entry.Context);
        }
        catch (Exception ex)
        {
            HandleFault(entry, _clock.Now, ex);
        }
    }

    private void InvokeSafe(ModuleEntry entry, double now, Action<IModule> callback)
    {
        try
        {
            callback(entry.Module);
        }
        catch (Exception ex)
        {
            HandleFault(entry, now, ex);
        }
    }

    private void InvokeSafe<TArg>(ModuleEntry entry, double now, Action<IModule, TArg> callback, TArg arg)
    {
        try
        {
            callback(entry.Module, arg);
        }
        catch (Exception ex)
        {
            HandleFault(entry, now, ex);
        }
    }

    private void HandleFault(ModuleEntry entry, double now, Exception ex)
    {
        entry.Logger.LogError(ex, "Module '{ModuleId}' threw an exception.", entry.Id);
        entry.RecordFault(now);

        if (entry.CountFaultsInWindow(now, FaultWindowSeconds) >= FaultLimit)
        {
            entry.State = ModuleState.Faulted;
            SafeStop(entry);
            _diagnostics.Notify(
                entry.Id,
                NotificationLevel.Error,
                $"Module '{entry.Id}' faulted ({FaultLimit} exceptions within {FaultWindowSeconds:0}s) and was stopped.");
        }
    }

    private static void SafeStop(ModuleEntry entry)
    {
        try
        {
            entry.Module.Stop();
        }
        catch (Exception ex)
        {
            entry.Logger.LogError(ex, "Module '{ModuleId}' threw while stopping.", entry.Id);
        }
        finally
        {
            entry.Context.Actions.ReleaseAll();
        }
    }

    private sealed class ModuleEntry
    {
        private readonly double[] _faultTimes = new double[FaultLimit];
        private int _faultWriteIndex;
        private int _faultCount;

        public ModuleEntry(
            IModule module,
            ModuleRegistrar registrar,
            ModuleContext context,
            ILogger logger,
            bool enabled)
        {
            Module = module;
            Id = module.Descriptor.Id;
            ActionPrefix = Id + ".";
            Context = context;
            Logger = logger;
            Enabled = enabled;
            State = enabled ? ModuleState.Stopped : ModuleState.Disabled;
            HighRateRequested = registrar.HighRateRequested;

            OwnedInputs = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < registrar.Inputs.Count; i++)
            {
                OwnedInputs.Add(registrar.Inputs[i].Id);
            }
        }

        public IModule Module { get; }
        public string Id { get; }
        public string ActionPrefix { get; }
        public ModuleContext Context { get; }
        public ILogger Logger { get; }
        public bool Enabled { get; set; }
        public ModuleState State { get; set; }
        public bool HighRateRequested { get; }
        public HashSet<string> OwnedInputs { get; }
        public List<LogicalInputEvent> InputBuffer { get; } = new(16);
        public List<ActionFeedback> FeedbackBuffer { get; } = new(16);

        public void RecordFault(double time)
        {
            _faultTimes[_faultWriteIndex] = time;
            _faultWriteIndex = (_faultWriteIndex + 1) % _faultTimes.Length;
            if (_faultCount < _faultTimes.Length)
            {
                _faultCount++;
            }
        }

        public int CountFaultsInWindow(double now, double windowSeconds)
        {
            var count = 0;
            for (var i = 0; i < _faultCount; i++)
            {
                if (now - _faultTimes[i] <= windowSeconds)
                {
                    count++;
                }
            }

            return count;
        }
    }

    private sealed class NullInputState : IInputState
    {
        public bool IsHeld(string id) => false;
        public float? Axis(string id) => null;
    }
}
