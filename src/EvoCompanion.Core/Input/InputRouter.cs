using EvoCompanion.Core.Actions;

namespace EvoCompanion.Core.Input;

public sealed class InputRouter
{
    private readonly object _sync = new();
    private Dictionary<string, List<InputBinding>> _bindings;
    private Dictionary<string, PassthroughOutput> _passthroughByInput;
    private readonly InputStateStore _state = new();

    public InputRouter(
        IReadOnlyDictionary<string, List<InputBinding>> bindings,
        IReadOnlyDictionary<string, PassthroughOutput>? passthroughByInput = null)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        _bindings = CloneBindings(bindings);
        _passthroughByInput = ClonePassthrough(passthroughByInput);
    }

    public IInputState State => _state;

    public event Action<string, bool, PassthroughOutput>? PassthroughRequested;

    public void UpdateBindings(
        IReadOnlyDictionary<string, List<InputBinding>> bindings,
        IReadOnlyDictionary<string, PassthroughOutput>? passthroughByInput = null)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        lock (_sync)
        {
            _bindings = CloneBindings(bindings);
            _passthroughByInput = ClonePassthrough(passthroughByInput);
        }
    }

    public int Route(in RawInputEvent raw, List<LogicalInputEvent> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        Dictionary<string, List<InputBinding>> bindings;
        Dictionary<string, PassthroughOutput> passthrough;
        lock (_sync)
        {
            bindings = _bindings;
            passthrough = _passthroughByInput;
        }

        var produced = 0;

        foreach (var kvp in bindings)
        {
            var logicalId = kvp.Key;
            var list = kvp.Value;

            for (var i = 0; i < list.Count; i++)
            {
                var binding = list[i];
                if (TryMatch(binding, in raw, out var ev))
                {
                    if (ev.Type == LogicalInputEventType.Axis)
                    {
                        _state.SetAxis(logicalId, ev.Value);
                    }
                    else
                    {
                        var pressed = ev.Type == LogicalInputEventType.Pressed;
                        _state.SetHeld(logicalId, pressed);

                        if (passthrough.TryGetValue(logicalId, out var pt))
                        {
                            PassthroughRequested?.Invoke(logicalId, pressed, pt);
                        }
                    }

                    destination.Add(new LogicalInputEvent(logicalId, ev.Type, ev.Value, raw.Timestamp));
                    produced++;
                }
            }
        }

        return produced;
    }

    public IReadOnlyList<LogicalInputEvent> Route(in RawInputEvent raw)
    {
        var list = new List<LogicalInputEvent>(2);
        Route(in raw, list);
        return list;
    }

    private static bool TryMatch(InputBinding binding, in RawInputEvent raw, out LogicalInputEvent matched)
    {
        switch (binding)
        {
            case KeyInputBinding kb when raw.SourceKind == RawInputSourceKind.Key:
                if (kb.ScanCode == (ushort)raw.Index && kb.Extended == raw.Extended)
                {
                    var pressed = raw.Value > 0.5f;
                    matched = new LogicalInputEvent(
                        string.Empty,
                        pressed ? LogicalInputEventType.Pressed : LogicalInputEventType.Released,
                        pressed ? 1f : 0f,
                        raw.Timestamp);
                    return true;
                }

                break;

            case DirectInputButtonBinding db when raw.SourceKind == RawInputSourceKind.DirectInputButton:
                if (db.Button == raw.Index &&
                    string.Equals(db.DeviceId, raw.DeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    var pressed = raw.Value > 0.5f;
                    matched = new LogicalInputEvent(
                        string.Empty,
                        pressed ? LogicalInputEventType.Pressed : LogicalInputEventType.Released,
                        pressed ? 1f : 0f,
                        raw.Timestamp);
                    return true;
                }

                break;

            case DirectInputAxisBinding da when raw.SourceKind == RawInputSourceKind.DirectInputAxis:
                if (da.Axis == raw.Index &&
                    string.Equals(da.DeviceId, raw.DeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    var v = NormalizeAxis(raw.Value, da.Invert, da.Deadzone);
                    matched = new LogicalInputEvent(
                        string.Empty,
                        LogicalInputEventType.Axis,
                        v,
                        raw.Timestamp);
                    return true;
                }

                break;
        }

        matched = default;
        return false;
    }

    public static float NormalizeAxis(float rawValue, bool invert, float deadzone)
    {
        var v = Math.Clamp(rawValue, -1f, 1f);
        if (invert)
        {
            v = -v;
        }

        var dz = Math.Clamp(deadzone, 0f, 0.99f);
        var abs = Math.Abs(v);
        if (abs <= dz)
        {
            return 0f;
        }

        var scaled = (abs - dz) / (1f - dz);
        return Math.Sign(v) * Math.Clamp(scaled, 0f, 1f);
    }

    private static Dictionary<string, List<InputBinding>> CloneBindings(
        IReadOnlyDictionary<string, List<InputBinding>> source)
    {
        var copy = new Dictionary<string, List<InputBinding>>(source.Count, StringComparer.Ordinal);
        foreach (var kvp in source)
        {
            copy[kvp.Key] = [.. kvp.Value];
        }

        return copy;
    }

    private static Dictionary<string, PassthroughOutput> ClonePassthrough(
        IReadOnlyDictionary<string, PassthroughOutput>? source)
    {
        if (source is null)
        {
            return new Dictionary<string, PassthroughOutput>(StringComparer.Ordinal);
        }

        return new Dictionary<string, PassthroughOutput>(source, StringComparer.Ordinal);
    }
}
