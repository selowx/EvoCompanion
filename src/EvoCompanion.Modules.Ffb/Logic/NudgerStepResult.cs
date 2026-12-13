namespace EvoCompanion.Modules.Ffb.Logic;

public readonly record struct NudgerStepResult(
    int EmitDirection,
    bool CompletedBatch,
    float UpdatedGainPct);
