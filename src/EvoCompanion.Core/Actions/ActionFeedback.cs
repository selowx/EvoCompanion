namespace EvoCompanion.Core.Actions;

public readonly record struct ActionFeedback(
    long RequestId,
    string ActionId,
    ActionResult Result,
    string Reason,
    double Timestamp);
