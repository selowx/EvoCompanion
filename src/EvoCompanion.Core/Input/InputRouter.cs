using EvoCompanion.Core.Actions;

namespace EvoCompanion.Core.Input;

public sealed class InputRouter
{
    private readonly object _sync = new();
    private readonly InputStateStore _state = new();
    private readonly HashSet<RawButtonKey> _heldRawButtons = [];
    private readonly HashSet<RawButtonKey> _suppressedSingleButtons = [];

    private List<CompiledCombo> _combos = [];
    private List<CompiledSingle> _singles = [];
    private Dictionary<string, PassthroughOutput> _passthroughByInput = new(StringComparer.Ordinal);

    public InputRouter(
        IReadOnlyDictionary<string, List<InputBinding>> bindings,
        IReadOnlyDictionary<string, PassthroughOutput>? passthroughByInput = null)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        CompileLocked(bindings, passthroughByInput);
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
            for (var i = 0; i < _combos.Count; i++)
            {
                if (_combos[i].IsActive)
                {
                    _state.SetHeld(_combos[i].LogicalId, false);
                }
            }

            _suppressedSingleButtons.Clear();
            CompileLocked(bindings, passthroughByInput);
        }
    }

    public int Route(in RawInputEvent raw, List<LogicalInputEvent> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        List<(string LogicalId, bool Pressed, PassthroughOutput Passthrough)>? passthroughEvents = null;
        var produced = 0;

        lock (_sync)
        {
            if (raw.SourceKind == RawInputSourceKind.DirectInputAxis)
            {
                for (var i = 0; i < _singles.Count; i++)
                {
                    var single = _singles[i];
                    if (TryMatchAxis(single.Binding, in raw, out var v))
                    {
                        _state.SetAxis(single.LogicalId, v);
                        destination.Add(new LogicalInputEvent(single.LogicalId, LogicalInputEventType.Axis, v, raw.Timestamp));
                        produced++;
                    }
                }
            }
            else if (raw.SourceKind is RawInputSourceKind.Key or RawInputSourceKind.DirectInputButton)
            {
                var rawKey = RawButtonKey.FromRaw(in raw);
                var pressed = raw.Value > 0.5f;

                if (pressed)
                {
                    _heldRawButtons.Add(rawKey);
                }
                else
                {
                    _heldRawButtons.Remove(rawKey);
                }

                // Pass 1: Evaluate combos first (ordered by specificity: most parts first).
                var anyComboActivatedOnThisPress = false;
                var maxActivatedComboSize = 0;

                for (var i = 0; i < _combos.Count; i++)
                {
                    var combo = _combos[i];
                    if (!combo.Contains(rawKey))
                    {
                        continue;
                    }

                    if (pressed)
                    {
                        if (!combo.IsActive && AllHeld(combo.Parts))
                        {
                            if (maxActivatedComboSize > 0 && combo.Parts.Length < maxActivatedComboSize)
                            {
                                continue;
                            }

                            combo.IsActive = true;
                            anyComboActivatedOnThisPress = true;
                            maxActivatedComboSize = combo.Parts.Length;
                            _state.SetHeld(combo.LogicalId, true);
                            if (_passthroughByInput.TryGetValue(combo.LogicalId, out var pt))
                            {
                                (passthroughEvents ??= new(2)).Add((combo.LogicalId, true, pt));
                            }

                            destination.Add(new LogicalInputEvent(combo.LogicalId, LogicalInputEventType.Pressed, 1f, raw.Timestamp));
                            produced++;
                        }
                    }
                    else if (combo.IsActive)
                    {
                        combo.IsActive = false;
                        _state.SetHeld(combo.LogicalId, false);
                        if (_passthroughByInput.TryGetValue(combo.LogicalId, out var pt))
                        {
                            (passthroughEvents ??= new(2)).Add((combo.LogicalId, false, pt));
                        }

                        destination.Add(new LogicalInputEvent(combo.LogicalId, LogicalInputEventType.Released, 0f, raw.Timestamp));
                        produced++;
                    }
                }

                // Pass 2: Evaluate standalone single bindings unless suppressed by a combo activation.
                var suppressSingle = false;
                if (pressed)
                {
                    if (anyComboActivatedOnThisPress)
                    {
                        _suppressedSingleButtons.Add(rawKey);
                        suppressSingle = true;
                    }
                    else if (_suppressedSingleButtons.Contains(rawKey))
                    {
                        suppressSingle = true;
                    }
                }
                else if (_suppressedSingleButtons.Remove(rawKey))
                {
                    suppressSingle = true;
                }

                if (!suppressSingle)
                {
                    for (var i = 0; i < _singles.Count; i++)
                    {
                        var single = _singles[i];
                        if (single.ButtonKey is { } key && key.Equals(rawKey))
                        {
                            _state.SetHeld(single.LogicalId, pressed);
                            if (_passthroughByInput.TryGetValue(single.LogicalId, out var pt))
                            {
                                (passthroughEvents ??= new(2)).Add((single.LogicalId, pressed, pt));
                            }

                            destination.Add(new LogicalInputEvent(
                                single.LogicalId,
                                pressed ? LogicalInputEventType.Pressed : LogicalInputEventType.Released,
                                pressed ? 1f : 0f,
                                raw.Timestamp));
                            produced++;
                        }
                    }
                }
            }
        }

        if (passthroughEvents is not null)
        {
            for (var i = 0; i < passthroughEvents.Count; i++)
            {
                var p = passthroughEvents[i];
                PassthroughRequested?.Invoke(p.LogicalId, p.Pressed, p.Passthrough);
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

    private bool AllHeld(RawButtonKey[] parts)
    {
        for (var i = 0; i < parts.Length; i++)
        {
            if (!_heldRawButtons.Contains(parts[i]))
            {
                return false;
            }
        }

        return true;
    }

    private void CompileLocked(
        IReadOnlyDictionary<string, List<InputBinding>> bindings,
        IReadOnlyDictionary<string, PassthroughOutput>? passthroughByInput)
    {
        var combos = new List<CompiledCombo>();
        var singles = new List<CompiledSingle>();

        foreach (var kvp in bindings)
        {
            var logicalId = kvp.Key;
            var list = kvp.Value;
            if (list is null)
            {
                continue;
            }

            for (var i = 0; i < list.Count; i++)
            {
                var binding = list[i];
                if (binding is ComboInputBinding combo)
                {
                    var partKeys = ExtractDistinctButtonKeys(combo.Parts);
                    if (partKeys.Length >= 2)
                    {
                        combos.Add(new CompiledCombo(logicalId, partKeys));
                    }
                    else if (partKeys.Length == 1)
                    {
                        singles.Add(new CompiledSingle(logicalId, combo.Parts[0], partKeys[0]));
                    }
                }
                else
                {
                    var key = RawButtonKey.TryFromBinding(binding, out var bk) ? bk : (RawButtonKey?)null;
                    singles.Add(new CompiledSingle(logicalId, binding, key));
                }
            }
        }

        // Sort descending by part count so more specific combos (e.g. 3 buttons) beat 2-button subsets.
        combos.Sort(static (a, b) => b.Parts.Length.CompareTo(a.Parts.Length));

        _combos = combos;
        _singles = singles;
        _passthroughByInput = passthroughByInput is null
            ? new Dictionary<string, PassthroughOutput>(StringComparer.Ordinal)
            : new Dictionary<string, PassthroughOutput>(passthroughByInput, StringComparer.Ordinal);
    }

    private static RawButtonKey[] ExtractDistinctButtonKeys(IReadOnlyList<InputBinding>? parts)
    {
        if (parts is null || parts.Count == 0)
        {
            return [];
        }

        var result = new List<RawButtonKey>(parts.Count);
        for (var i = 0; i < parts.Count; i++)
        {
            if (RawButtonKey.TryFromBinding(parts[i], out var key) && !result.Contains(key))
            {
                result.Add(key);
            }
        }

        return result.ToArray();
    }

    private static bool TryMatchAxis(InputBinding binding, in RawInputEvent raw, out float value)
    {
        if (binding is DirectInputAxisBinding da &&
            da.Axis == raw.Index &&
            string.Equals(da.DeviceId, raw.DeviceId, StringComparison.OrdinalIgnoreCase))
        {
            value = NormalizeAxis(raw.Value, da.Invert, da.Deadzone);
            return true;
        }

        value = 0f;
        return false;
    }

    private sealed class CompiledCombo(string logicalId, RawButtonKey[] parts)
    {
        public string LogicalId { get; } = logicalId;
        public RawButtonKey[] Parts { get; } = parts;
        public bool IsActive { get; set; }

        public bool Contains(RawButtonKey key)
        {
            for (var i = 0; i < Parts.Length; i++)
            {
                if (Parts[i].Equals(key))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private readonly record struct CompiledSingle(string LogicalId, InputBinding Binding, RawButtonKey? ButtonKey);

    private readonly struct RawButtonKey : IEquatable<RawButtonKey>
    {
        public RawButtonKey(RawInputSourceKind sourceKind, string deviceId, int index, bool extended)
        {
            SourceKind = sourceKind;
            DeviceId = sourceKind == RawInputSourceKind.Key ? string.Empty : (deviceId ?? string.Empty);
            Index = index;
            Extended = sourceKind == RawInputSourceKind.Key && extended;
        }

        public RawInputSourceKind SourceKind { get; }
        public string DeviceId { get; }
        public int Index { get; }
        public bool Extended { get; }

        public static RawButtonKey FromRaw(in RawInputEvent raw) =>
            new(raw.SourceKind, raw.DeviceId, raw.Index, raw.Extended);

        public static bool TryFromBinding(InputBinding binding, out RawButtonKey key)
        {
            switch (binding)
            {
                case KeyInputBinding kb:
                    key = new RawButtonKey(RawInputSourceKind.Key, string.Empty, kb.ScanCode, kb.Extended);
                    return true;

                case DirectInputButtonBinding db:
                    key = new RawButtonKey(RawInputSourceKind.DirectInputButton, db.DeviceId, db.Button, false);
                    return true;

                default:
                    key = default;
                    return false;
            }
        }

        public bool Equals(RawButtonKey other) =>
            SourceKind == other.SourceKind &&
            Index == other.Index &&
            Extended == other.Extended &&
            string.Equals(DeviceId, other.DeviceId, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => obj is RawButtonKey other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(SourceKind, StringComparer.OrdinalIgnoreCase.GetHashCode(DeviceId), Index, Extended);
    }
}
