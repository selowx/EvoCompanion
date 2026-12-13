namespace EvoCompanion.Core.Actions;

public sealed class NullEmitter : IOutputEmitter
{
    private readonly object _sync = new();
    private readonly List<string> _events = [];

    public bool IsAvailable { get; set; } = true;

    public IReadOnlyList<string> Events
    {
        get
        {
            lock (_sync)
            {
                return [.. _events];
            }
        }
    }

    public int ReleaseAllCount { get; private set; }

    public void KeyDown(ushort scanCode, bool extended)
    {
        lock (_sync)
        {
            _events.Add($"KeyDown:{scanCode}:{extended}");
        }
    }

    public void KeyUp(ushort scanCode, bool extended)
    {
        lock (_sync)
        {
            _events.Add($"KeyUp:{scanCode}:{extended}");
        }
    }

    public void SetVJoyButton(uint device, uint button, bool pressed)
    {
        lock (_sync)
        {
            _events.Add($"VJoyBtn:{device}:{button}:{(pressed ? 1 : 0)}");
        }
    }

    public void SetVJoyAxis(uint device, int axis, float value)
    {
        lock (_sync)
        {
            _events.Add($"VJoyAxis:{device}:{axis}:{value:0.###}");
        }
    }

    public void ReleaseAll()
    {
        lock (_sync)
        {
            ReleaseAllCount++;
            _events.Add("ReleaseAll");
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _events.Clear();
            ReleaseAllCount = 0;
        }
    }

    public void Dispose()
    {
        ReleaseAll();
    }
}
