using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Blinker.Logic;

public sealed record BlinkerDiagnostics(
    BlinkerState State,
    BlinkerDirection Direction,
    IndicatorState TrackedState,
    float SteerAngleDeg,
    float SignedProgressDeg,
    float ArmThresholdDeg,
    float ReturnThresholdDeg,
    bool SteerAvailable,
    string UnavailableReason,
    ResolvedTrackingSource TrackingSource,
    double? LastEmitTime,
    int EmitCount);
