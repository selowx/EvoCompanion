namespace EvoCompanion.Core.Input;

public sealed class BindingLearner
{
    public const float AxisTravelThreshold = 0.5f;
    public const int MaxComboParts = 4;

    private readonly bool _allowCombos;
    private readonly Dictionary<(string DeviceId, int Axis), float> _axisBaselines = new();
    private readonly List<InputBinding> _capturedParts = new(MaxComboParts);

    public BindingLearner(bool allowCombos = false)
    {
        _allowCombos = allowCombos;
    }

    public IReadOnlyList<InputBinding> CapturedParts => _capturedParts;

    public void Reset()
    {
        _axisBaselines.Clear();
        _capturedParts.Clear();
    }

    public bool TryFeed(in RawInputEvent raw, out InputBinding? learned)
    {
        if (!_allowCombos)
        {
            return TryFeedSingle(in raw, out learned);
        }

        switch (raw.SourceKind)
        {
            case RawInputSourceKind.Key:
            case RawInputSourceKind.DirectInputButton:
                var part = CreateButtonPart(in raw);
                var pressed = raw.Value > 0.5f;

                if (pressed)
                {
                    if (!ContainsPart(_capturedParts, part) && _capturedParts.Count < MaxComboParts)
                    {
                        _capturedParts.Add(part);
                    }

                    learned = null;
                    return false;
                }

                // Release commits the captured single button or multi-button combo.
                if (_capturedParts.Count > 0 && ContainsPart(_capturedParts, part))
                {
                    learned = _capturedParts.Count == 1
                        ? _capturedParts[0]
                        : new ComboInputBinding([.. _capturedParts]);
                    _capturedParts.Clear();
                    return true;
                }

                learned = null;
                return false;

            case RawInputSourceKind.DirectInputAxis:
                // Ignore axis movement while the user is holding buttons for a combo.
                if (_capturedParts.Count > 0)
                {
                    learned = null;
                    return false;
                }

                return TryFeedAxis(in raw, out learned);

            default:
                learned = null;
                return false;
        }
    }

    private bool TryFeedSingle(in RawInputEvent raw, out InputBinding? learned)
    {
        switch (raw.SourceKind)
        {
            case RawInputSourceKind.Key when raw.Value > 0.5f:
                learned = new KeyInputBinding((ushort)raw.Index, raw.Extended);
                return true;

            case RawInputSourceKind.DirectInputButton when raw.Value > 0.5f:
                learned = new DirectInputButtonBinding(raw.DeviceId, raw.Index);
                return true;

            case RawInputSourceKind.DirectInputAxis:
                return TryFeedAxis(in raw, out learned);

            default:
                learned = null;
                return false;
        }
    }

    private bool TryFeedAxis(in RawInputEvent raw, out InputBinding? learned)
    {
        var key = (raw.DeviceId, raw.Index);
        if (!_axisBaselines.TryGetValue(key, out var baseline))
        {
            _axisBaselines[key] = raw.Value;
            learned = null;
            return false;
        }

        if (Math.Abs(raw.Value - baseline) > AxisTravelThreshold)
        {
            learned = new DirectInputAxisBinding(raw.DeviceId, raw.Index);
            return true;
        }

        learned = null;
        return false;
    }

    private static InputBinding CreateButtonPart(in RawInputEvent raw) =>
        raw.SourceKind == RawInputSourceKind.Key
            ? new KeyInputBinding((ushort)raw.Index, raw.Extended)
            : new DirectInputButtonBinding(raw.DeviceId, raw.Index);

    private static bool ContainsPart(List<InputBinding> list, InputBinding candidate)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (PartsEqual(list[i], candidate))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PartsEqual(InputBinding a, InputBinding b) => (a, b) switch
    {
        (KeyInputBinding ka, KeyInputBinding kb) => ka.ScanCode == kb.ScanCode && ka.Extended == kb.Extended,
        (DirectInputButtonBinding da, DirectInputButtonBinding db) =>
            da.Button == db.Button && string.Equals(da.DeviceId, db.DeviceId, StringComparison.OrdinalIgnoreCase),
        _ => Equals(a, b)
    };
}
