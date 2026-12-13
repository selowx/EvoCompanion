namespace EvoCompanion.Core.Modules;

public sealed record NotificationMessage(
    string ModuleId,
    NotificationLevel Level,
    string Text,
    double Timestamp);
