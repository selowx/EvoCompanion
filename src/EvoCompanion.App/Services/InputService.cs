using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Config;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Timing;
using EvoCompanion.Input.Windows;
using EvoCompanion.Input.Windows.DirectInput;
using EvoCompanion.Input.Windows.Keyboard;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.App.Services;

public sealed class InputService : IDisposable
{
    private readonly HiddenWindow _hiddenWindow;
    private readonly DirectInputListener _directInput;
    private readonly LowLevelKeyboardHook _keyboardHook;
    private readonly InputRouter _router;
    private readonly Action<LogicalInputEvent> _onLogicalEvent;
    private readonly Action<PassthroughOutput, bool> _onPassthrough;

    private readonly object _learnLock = new();
    private BindingLearner? _activeLearner;
    private Action<InputBinding>? _onLearned;

    public InputService(
        BindingsFile bindings,
        Action<LogicalInputEvent> onLogicalEvent,
        Action<PassthroughOutput, bool> onPassthrough,
        ILoggerFactory loggerFactory,
        IClock? clock = null)
    {
        _onLogicalEvent = onLogicalEvent ?? throw new ArgumentNullException(nameof(onLogicalEvent));
        _onPassthrough = onPassthrough ?? throw new ArgumentNullException(nameof(onPassthrough));

        _router = new InputRouter(bindings.Inputs, ExtractPassthrough(bindings));
        _router.PassthroughRequested += (_, pressed, pt) => _onPassthrough(pt, pressed);

        _hiddenWindow = new HiddenWindow();
        _directInput = new DirectInputListener(
            _hiddenWindow,
            new HighResolutionTickTimer(),
            500.0,
            loggerFactory.CreateLogger<DirectInputListener>(),
            clock);
        _keyboardHook = new LowLevelKeyboardHook(clock);

        _directInput.InputReceived += OnRawInput;
        _keyboardHook.InputReceived += OnRawInput;
    }

    public IInputState InputState => _router.State;
    public event Action? EscapePressed;

    public void Start()
    {
        _directInput.Start();
        _keyboardHook.Start();
    }

    public void Stop()
    {
        _keyboardHook.Stop();
        _directInput.Stop();
    }

    public void UpdateBindings(BindingsFile bindings)
    {
        _router.UpdateBindings(bindings.Inputs, ExtractPassthrough(bindings));
    }

    public void BeginLearn(Action<InputBinding> onLearned)
    {
        lock (_learnLock)
        {
            _activeLearner = new BindingLearner();
            _onLearned = onLearned;
        }
    }

    public void CancelLearn()
    {
        lock (_learnLock)
        {
            _activeLearner = null;
            _onLearned = null;
        }
    }

    public void Dispose()
    {
        _directInput.InputReceived -= OnRawInput;
        _keyboardHook.InputReceived -= OnRawInput;
        _keyboardHook.Dispose();
        _directInput.Dispose();
        _hiddenWindow.Dispose();
    }

    private void OnRawInput(RawInputEvent raw)
    {
        Action<InputBinding>? callback = null;
        InputBinding? learned = null;

        lock (_learnLock)
        {
            if (_activeLearner is not null && _activeLearner.TryFeed(in raw, out learned) && learned is not null)
            {
                callback = _onLearned;
                _activeLearner = null;
                _onLearned = null;
            }
        }

        if (callback is not null && learned is not null)
        {
            callback(learned);
            return;
        }

        if (raw.SourceKind == RawInputSourceKind.Key && raw.Index == 0x01 && raw.Value > 0.5f)
        {
            EscapePressed?.Invoke();
        }

        var routed = _router.Route(in raw);
        for (var i = 0; i < routed.Count; i++)
        {
            _onLogicalEvent(routed[i]);
        }
    }

    private static Dictionary<string, PassthroughOutput> ExtractPassthrough(BindingsFile bindings)
    {
        var map = new Dictionary<string, PassthroughOutput>(StringComparer.Ordinal);
        foreach (var kvp in bindings.Actions)
        {
            if (kvp.Value is PassthroughOutput pt && !string.IsNullOrWhiteSpace(pt.SourceInputId))
            {
                map[pt.SourceInputId] = pt;
            }
        }

        return map;
    }
}
