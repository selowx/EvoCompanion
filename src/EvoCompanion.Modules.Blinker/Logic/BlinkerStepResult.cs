namespace EvoCompanion.Modules.Blinker.Logic;

public readonly record struct BlinkerStepResult(
    BlinkerDirection EmitCancel,
    bool WarnUnconfirmed);
