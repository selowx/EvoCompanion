using EvoCompanion.Core.Actions;
using EvoCompanion.Core.Input;
using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Core.Modules;

public readonly struct TickContext
{
    public double Time { get; init; }
    public double Dt { get; init; }
    public TelemetryFrame Frame { get; init; }
    public SessionInfo? Session { get; init; }
    public IReadOnlyList<LogicalInputEvent> Inputs { get; init; }
    public IInputState InputState { get; init; }
    public IReadOnlyList<HighRateSample> HighRate { get; init; }
    public IReadOnlyList<ActionFeedback> Feedback { get; init; }
}
