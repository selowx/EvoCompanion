using EvoCompanion.Core.Bus;

namespace EvoCompanion.Core.Telemetry;

public interface ITelemetrySource : IAsyncDisposable
{
    string Name { get; }
    TelemetrySourceState State { get; }
    event Action<SessionInfo>? SessionChanged;
    Task StartAsync(TelemetryHub hub, CancellationToken ct);
}
