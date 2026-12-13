namespace EvoCompanion.Core.Input;

public sealed class BindingLearner
{
    public const float AxisTravelThreshold = 0.5f;

    private readonly Dictionary<(string DeviceId, int Axis), float> _axisBaselines = new();

    public void Reset()
    {
        _axisBaselines.Clear();
    }

    public bool TryFeed(in RawInputEvent raw, out InputBinding? learned)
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

            default:
                learned = null;
                return false;
        }
    }
}
