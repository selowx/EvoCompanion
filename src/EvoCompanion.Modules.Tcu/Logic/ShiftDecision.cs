namespace EvoCompanion.Modules.Tcu.Logic;

public readonly record struct ShiftDecision(
    ShiftDecisionKind Kind,
    int Steps,
    ShiftDecisionReason Reason)
{
    public static ShiftDecision None(ShiftDecisionReason reason = ShiftDecisionReason.None) =>
        new(ShiftDecisionKind.None, 0, reason);
}
