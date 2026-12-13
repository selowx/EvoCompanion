using System.Threading.Channels;
using EvoCompanion.Core.Actions.Gates;
using EvoCompanion.Core.Timing;
using EvoCompanion.Core.Util;

namespace EvoCompanion.Core.Actions;

public sealed class ActionDispatcher : IDisposable
{
    public const double DefaultPulseMinIntervalSeconds = 0.030;

    private readonly IClock _clock;
    private readonly IOutputEmitter _emitter;
    private readonly IReadOnlyList<IActionGate> _gates;
    private readonly Dictionary<string, LogicalActionDef> _actionDefs;
    private readonly KillSwitchGate? _killSwitch;
    private readonly double _pulseMinIntervalSeconds;

    private readonly object _bindingsLock = new();
    private Dictionary<string, OutputBinding> _outputBindings;

    private readonly Channel<ActionRequest> _channel = Channel.CreateUnbounded<ActionRequest>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    private readonly Channel<(PassthroughOutput Output, bool Pressed)> _passthroughChannel =
        Channel.CreateUnbounded<(PassthroughOutput, bool)>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    private readonly object _pumpLock = new();
    private readonly List<ScheduledRelease> _scheduledReleases = new(16);
    private readonly List<HeldOutput> _heldOutputs = new(16);
    private readonly HashSet<(uint Device, int Axis)> _touchedAxes = [];
    private readonly Dictionary<string, RateLimiter> _rateLimiters = new(StringComparer.Ordinal);

    private int _pendingQueueCount;
    private long _droppedCount;

    public ActionDispatcher(
        IClock clock,
        IOutputEmitter emitter,
        IReadOnlyList<IActionGate> gates,
        IReadOnlyDictionary<string, OutputBinding> outputBindings,
        IReadOnlyDictionary<string, LogicalActionDef> actionDefs,
        KillSwitchGate? killSwitch = null,
        double pulseMinIntervalSeconds = DefaultPulseMinIntervalSeconds)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _emitter = emitter ?? throw new ArgumentNullException(nameof(emitter));
        _gates = gates ?? throw new ArgumentNullException(nameof(gates));
        ArgumentNullException.ThrowIfNull(outputBindings);
        ArgumentNullException.ThrowIfNull(actionDefs);

        _outputBindings = new Dictionary<string, OutputBinding>(outputBindings, StringComparer.Ordinal);
        _actionDefs = new Dictionary<string, LogicalActionDef>(actionDefs, StringComparer.Ordinal);
        _killSwitch = killSwitch;
        _pulseMinIntervalSeconds = pulseMinIntervalSeconds;

        if (_killSwitch is not null)
        {
            _killSwitch.StateChanged += OnKillSwitchChanged;
        }
    }

    public int PendingQueueCount => Volatile.Read(ref _pendingQueueCount);
    public long DroppedCount => Volatile.Read(ref _droppedCount);

    public event Action<ActionFeedback>? FeedbackProduced;

    public void UpdateBindings(IReadOnlyDictionary<string, OutputBinding> outputBindings)
    {
        ArgumentNullException.ThrowIfNull(outputBindings);
        lock (_bindingsLock)
        {
            _outputBindings = new Dictionary<string, OutputBinding>(outputBindings, StringComparer.Ordinal);
        }
    }

    public void Enqueue(ActionRequest request)
    {
        Interlocked.Increment(ref _pendingQueueCount);
        _channel.Writer.TryWrite(request);
    }

    public void EnqueuePassthrough(PassthroughOutput output, bool pressed)
    {
        ArgumentNullException.ThrowIfNull(output);
        _passthroughChannel.Writer.TryWrite((output, pressed));
    }

    public void Pump()
    {
        lock (_pumpLock)
        {
            var now = _clock.Now;

            ProcessScheduledReleases(now);

            while (_passthroughChannel.Reader.TryRead(out var pt))
            {
                ProcessPassthrough(pt.Output, pt.Pressed);
            }

            while (_channel.Reader.TryRead(out var req))
            {
                Interlocked.Decrement(ref _pendingQueueCount);
                ProcessRequest(in req, now);
            }
        }
    }

    public void ReleaseAll()
    {
        lock (_pumpLock)
        {
            for (var i = _scheduledReleases.Count - 1; i >= 0; i--)
            {
                EmitUp(_scheduledReleases[i].Binding);
            }

            _scheduledReleases.Clear();

            for (var i = _heldOutputs.Count - 1; i >= 0; i--)
            {
                EmitUp(_heldOutputs[i].Binding);
            }

            _heldOutputs.Clear();

            foreach (var (device, axis) in _touchedAxes)
            {
                _emitter.SetVJoyAxis(device, axis, 0f);
            }

            _touchedAxes.Clear();
            _emitter.ReleaseAll();
        }
    }

    public void Dispose()
    {
        if (_killSwitch is not null)
        {
            _killSwitch.StateChanged -= OnKillSwitchChanged;
        }

        ReleaseAll();
    }

    private void OnKillSwitchChanged(bool engaged)
    {
        if (engaged)
        {
            ReleaseAll();
        }
    }

    private void ProcessScheduledReleases(double now)
    {
        for (var i = _scheduledReleases.Count - 1; i >= 0; i--)
        {
            var item = _scheduledReleases[i];
            if (now >= item.ReleaseAt)
            {
                EmitUp(item.Binding);
                _scheduledReleases.RemoveAt(i);
            }
        }
    }

    private void ProcessPassthrough(PassthroughOutput output, bool pressed)
    {
        if (!pressed)
        {
            _emitter.SetVJoyButton(output.Device, output.Button, false);
            RemoveHeldByBinding(output);
            return;
        }

        if (!_emitter.IsAvailable)
        {
            return;
        }

        for (var i = 0; i < _gates.Count; i++)
        {
            if (!_gates[i].Allows(output, out _))
            {
                return;
            }
        }

        _emitter.SetVJoyButton(output.Device, output.Button, true);
        TrackHeld("passthrough", output.SourceInputId, output);
    }

    private void ProcessRequest(in ActionRequest req, double now)
    {
        if (req.Kind == ActionRequestKind.ReleaseAll)
        {
            if (string.IsNullOrEmpty(req.ModuleId))
            {
                ReleaseAll();
            }
            else
            {
                ReleaseForModule(req.ModuleId);
            }

            return;
        }

        OutputBinding? binding;
        lock (_bindingsLock)
        {
            _outputBindings.TryGetValue(req.ActionId, out binding);
        }

        if (binding is null)
        {
            EmitFeedback(req.RequestId, req.ActionId, ActionResult.Dropped, "Unbound", now);
            return;
        }

        if (req.Kind == ActionRequestKind.Release)
        {
            EmitUp(binding);
            RemoveHeld(req.ModuleId, req.ActionId);
            EmitFeedback(req.RequestId, req.ActionId, ActionResult.Sent, string.Empty, now);
            return;
        }

        for (var i = 0; i < _gates.Count; i++)
        {
            if (!_gates[i].Allows(binding, out var reason))
            {
                EmitFeedback(req.RequestId, req.ActionId, ActionResult.Dropped, reason, now);
                return;
            }
        }

        if (binding is VJoyButtonOutput or VJoyAxisOutput or PassthroughOutput && !_emitter.IsAvailable)
        {
            EmitFeedback(req.RequestId, req.ActionId, ActionResult.Dropped, "vJoyUnavailable", now);
            return;
        }

        switch (req.Kind)
        {
            case ActionRequestKind.Pulse:
                if (!TryAcquireRateLimit(req.ActionId, now))
                {
                    EmitFeedback(req.RequestId, req.ActionId, ActionResult.Dropped, "RateLimited", now);
                    return;
                }

                var pulseMs = req.PulseMs ??
                    (_actionDefs.TryGetValue(req.ActionId, out var def) ? def.DefaultPulseMs : 40);
                if (pulseMs <= 0)
                {
                    pulseMs = 40;
                }

                EmitDown(binding);
                _scheduledReleases.Add(new ScheduledRelease(
                    req.ModuleId,
                    req.ActionId,
                    binding,
                    now + pulseMs / 1000.0));
                EmitFeedback(req.RequestId, req.ActionId, ActionResult.Sent, string.Empty, now);
                break;

            case ActionRequestKind.Hold:
                EmitDown(binding);
                TrackHeld(req.ModuleId, req.ActionId, binding);
                EmitFeedback(req.RequestId, req.ActionId, ActionResult.Sent, string.Empty, now);
                break;

            case ActionRequestKind.SetAxis:
                if (binding is VJoyAxisOutput axisOutput)
                {
                    _emitter.SetVJoyAxis(axisOutput.Device, axisOutput.Axis, req.AxisValue);
                    _touchedAxes.Add((axisOutput.Device, axisOutput.Axis));
                    EmitFeedback(req.RequestId, req.ActionId, ActionResult.Sent, string.Empty, now);
                }
                else
                {
                    EmitFeedback(req.RequestId, req.ActionId, ActionResult.Dropped, "InvalidBindingForAxis", now);
                }

                break;
        }
    }

    private void ReleaseForModule(string moduleId)
    {
        for (var i = _scheduledReleases.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_scheduledReleases[i].ModuleId, moduleId, StringComparison.Ordinal))
            {
                EmitUp(_scheduledReleases[i].Binding);
                _scheduledReleases.RemoveAt(i);
            }
        }

        for (var i = _heldOutputs.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_heldOutputs[i].ModuleId, moduleId, StringComparison.Ordinal))
            {
                EmitUp(_heldOutputs[i].Binding);
                _heldOutputs.RemoveAt(i);
            }
        }
    }

    private bool TryAcquireRateLimit(string actionId, double now)
    {
        if (!_rateLimiters.TryGetValue(actionId, out var limiter))
        {
            limiter = new RateLimiter(_pulseMinIntervalSeconds);
            _rateLimiters[actionId] = limiter;
        }

        return limiter.TryAcquire(now);
    }

    private void TrackHeld(string moduleId, string actionId, OutputBinding binding)
    {
        for (var i = 0; i < _heldOutputs.Count; i++)
        {
            if (string.Equals(_heldOutputs[i].ModuleId, moduleId, StringComparison.Ordinal) &&
                string.Equals(_heldOutputs[i].ActionId, actionId, StringComparison.Ordinal))
            {
                _heldOutputs[i] = new HeldOutput(moduleId, actionId, binding);
                return;
            }
        }

        _heldOutputs.Add(new HeldOutput(moduleId, actionId, binding));
    }

    private void RemoveHeld(string moduleId, string actionId)
    {
        for (var i = _heldOutputs.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_heldOutputs[i].ModuleId, moduleId, StringComparison.Ordinal) &&
                string.Equals(_heldOutputs[i].ActionId, actionId, StringComparison.Ordinal))
            {
                _heldOutputs.RemoveAt(i);
            }
        }
    }

    private void RemoveHeldByBinding(OutputBinding binding)
    {
        for (var i = _heldOutputs.Count - 1; i >= 0; i--)
        {
            if (Equals(_heldOutputs[i].Binding, binding))
            {
                _heldOutputs.RemoveAt(i);
            }
        }
    }

    private void EmitDown(OutputBinding binding)
    {
        switch (binding)
        {
            case KeyOutput key:
                _emitter.KeyDown(key.ScanCode, key.Extended);
                break;
            case VJoyButtonOutput btn:
                _emitter.SetVJoyButton(btn.Device, btn.Button, true);
                break;
            case PassthroughOutput pt:
                _emitter.SetVJoyButton(pt.Device, pt.Button, true);
                break;
        }
    }

    private void EmitUp(OutputBinding binding)
    {
        switch (binding)
        {
            case KeyOutput key:
                _emitter.KeyUp(key.ScanCode, key.Extended);
                break;
            case VJoyButtonOutput btn:
                _emitter.SetVJoyButton(btn.Device, btn.Button, false);
                break;
            case PassthroughOutput pt:
                _emitter.SetVJoyButton(pt.Device, pt.Button, false);
                break;
        }
    }

    private void EmitFeedback(long requestId, string actionId, ActionResult result, string reason, double now)
    {
        if (result == ActionResult.Dropped)
        {
            Interlocked.Increment(ref _droppedCount);
        }

        FeedbackProduced?.Invoke(new ActionFeedback(requestId, actionId, result, reason, now));
    }

    private readonly record struct ScheduledRelease(
        string ModuleId,
        string ActionId,
        OutputBinding Binding,
        double ReleaseAt);

    private readonly record struct HeldOutput(
        string ModuleId,
        string ActionId,
        OutputBinding Binding);
}
