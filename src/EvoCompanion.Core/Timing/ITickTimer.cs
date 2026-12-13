namespace EvoCompanion.Core.Timing;

public interface ITickTimer : IDisposable
{
    bool WaitNext(TimeSpan interval, CancellationToken ct);
}
