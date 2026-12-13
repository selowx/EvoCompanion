namespace EvoCompanion.Core.Actions;

public sealed class ActionSinkForModule : IActionSink
{
    private static long _nextRequestId;

    private readonly string _moduleId;
    private readonly ActionDispatcher _dispatcher;

    public ActionSinkForModule(string moduleId, ActionDispatcher dispatcher)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        _moduleId = moduleId;
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public long Pulse(string id, int? ms = null)
    {
        var reqId = Interlocked.Increment(ref _nextRequestId);
        _dispatcher.Enqueue(new ActionRequest(reqId, _moduleId, id, ActionRequestKind.Pulse, ms));
        return reqId;
    }

    public long Hold(string id)
    {
        var reqId = Interlocked.Increment(ref _nextRequestId);
        _dispatcher.Enqueue(new ActionRequest(reqId, _moduleId, id, ActionRequestKind.Hold));
        return reqId;
    }

    public long Release(string id)
    {
        var reqId = Interlocked.Increment(ref _nextRequestId);
        _dispatcher.Enqueue(new ActionRequest(reqId, _moduleId, id, ActionRequestKind.Release));
        return reqId;
    }

    public long SetAxis(string id, float v)
    {
        var reqId = Interlocked.Increment(ref _nextRequestId);
        _dispatcher.Enqueue(new ActionRequest(reqId, _moduleId, id, ActionRequestKind.SetAxis, AxisValue: v));
        return reqId;
    }

    public void ReleaseAll()
    {
        var reqId = Interlocked.Increment(ref _nextRequestId);
        _dispatcher.Enqueue(new ActionRequest(reqId, _moduleId, string.Empty, ActionRequestKind.ReleaseAll));
    }
}
