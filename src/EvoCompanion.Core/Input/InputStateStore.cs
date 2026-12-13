using System.Collections.Concurrent;

namespace EvoCompanion.Core.Input;

public sealed class InputStateStore : IInputState
{
    private readonly ConcurrentDictionary<string, bool> _held = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, float> _axes = new(StringComparer.Ordinal);

    public bool IsHeld(string id)
    {
        return _held.TryGetValue(id, out var held) && held;
    }

    public float? Axis(string id)
    {
        return _axes.TryGetValue(id, out var val) ? val : null;
    }

    public void SetHeld(string id, bool held)
    {
        _held[id] = held;
    }

    public void SetAxis(string id, float value)
    {
        _axes[id] = value;
    }

    public void Clear()
    {
        _held.Clear();
        _axes.Clear();
    }
}
