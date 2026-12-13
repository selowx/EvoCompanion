using EvoCompanion.Core.Actions;

namespace EvoCompanion.Core.Tests.Fakes;

public sealed class FakeActionSink : IActionSink
{
    private long _nextId = 1;

    public List<(string Kind, string Id, int? Ms, float Value)> Calls { get; } = [];
    public int ReleaseAllCount { get; private set; }

    public long Pulse(string id, int? ms = null)
    {
        Calls.Add(("Pulse", id, ms, 0f));
        return _nextId++;
    }

    public long Hold(string id)
    {
        Calls.Add(("Hold", id, null, 0f));
        return _nextId++;
    }

    public long Release(string id)
    {
        Calls.Add(("Release", id, null, 0f));
        return _nextId++;
    }

    public long SetAxis(string id, float v)
    {
        Calls.Add(("SetAxis", id, null, v));
        return _nextId++;
    }

    public void ReleaseAll()
    {
        ReleaseAllCount++;
    }
}
