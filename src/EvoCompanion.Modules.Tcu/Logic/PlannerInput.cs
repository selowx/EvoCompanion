using EvoCompanion.Core.Telemetry;

namespace EvoCompanion.Modules.Tcu.Logic;

public readonly struct PlannerInput
{
    public double Time { get; init; }
    public double Dt { get; init; }
    public TelemetryFrame Frame { get; init; }
    public ConditionedSignals Signals { get; init; }
    public TcuSettings Settings { get; init; }
    public TcuModeProfile Profile { get; init; }
    public ShiftCurves Curves { get; init; }
    public GearRatioLearner Learner { get; init; }
    public bool ExecutorBusy { get; init; }
    public double LastShiftTime { get; init; }
    public double LastUpshiftTime { get; init; }
    public int MaxGear { get; init; }

    // Extension points populated in M11
    public TcuHoldFlags Holds { get; init; }
    public bool SlipActive { get; init; }
    public bool DriftHold { get; init; }
    public int KickdownSteps { get; init; }
    public TcuSelector Selector { get; init; }
    public bool RearLocking { get; init; }
    public bool IsCruising { get; init; }
    public TcuMode EffectiveMode { get; init; }
}
