using EvoCompanion.Core.Bus;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Core.Actions.Gates;

public sealed class GameLiveGate : IActionGate
{
    private readonly Func<TelemetryFrame> _frameProvider;

    public GameLiveGate(TelemetryHub hub)
    {
        ArgumentNullException.ThrowIfNull(hub);
        _frameProvider = () => hub.Latest;
    }

    public GameLiveGate(Func<TelemetryFrame> frameProvider)
    {
        _frameProvider = frameProvider ?? throw new ArgumentNullException(nameof(frameProvider));
    }

    public bool Allows(OutputBinding binding, out string reason)
    {
        var frame = _frameProvider();
        if (frame.Status == GameStatus.Live && frame.IsFresh)
        {
            reason = string.Empty;
            return true;
        }

        reason = "GameNotLive";
        return false;
    }
}
