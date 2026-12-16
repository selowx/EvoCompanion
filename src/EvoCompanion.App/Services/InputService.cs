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
    private Action<IReadOnlyList<InputBinding>>? _onLearnProgress;
    private int _lastProgressCount;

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

    public void BeginLearn(
        Action<InputBinding> onLearned,
        bool allowCombos = false,
        Action<IReadOnlyList<InputBinding>>? onProgress = null)
    {
        lock (_learnLock)
        {
            _activeLearner = new BindingLearner(allowCombos);
            _onLearned = onLearned;
            _onLearnProgress = onProgress;
            _lastProgressCount = 0;
        }
    }

    public void CancelLearn()
    {
        lock (_learnLock)
        {
            _activeLearner = null;
            _onLearned = null;
            _onLearnProgress = null;
            _lastProgressCount = 0;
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
        Action<IReadOnlyList<InputBinding>>? progressCallback = null;
        InputBinding[]? progressSnapshot = null;
        var consumedByLearner = false;

        lock (_learnLock)
        {
            if (_activeLearner is not null)
            {
                consumedByLearner = true;
                if (_activeLearner.TryFeed(in raw, out learned) && learned is not null)
                {
                    callback = _onLearned;
                    _activeLearner = null;
                    _onLearned = null;
                    _onLearnProgress = null;
                    _lastProgressCount = 0;
                }
                else if (_onLearnProgress is not null && _activeLearner.CapturedParts.Count != _lastProgressCount)
                {
                    _lastProgressCount = _activeLearner.CapturedParts.Count;
                    progressCallback = _onLearnProgress;
                    progressSnapshot = [.. _activeLearner.CapturedParts];
                }
            }
        }

        if (callback is not null && learned is not null)
        {
            callback(learned);
            return;
        }

        if (progressCallback is not null && progressSnapshot is not null)
        {
            progressCallback(progressSnapshot);
        }

        if (consumedByLearner)
        {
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
