namespace EvoCompanion.Core.Input;

public interface IRawInputSource : IDisposable
{
    string Name { get; }
    event Action<RawInputEvent>? InputReceived;
    void Start();
    void Stop();
}
