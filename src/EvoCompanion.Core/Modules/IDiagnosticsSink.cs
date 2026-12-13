namespace EvoCompanion.Core.Modules;

public interface IDiagnosticsSink
{
    void Publish<T>(T snapshot) where T : class;
    void Notify(NotificationLevel level, string text);
}
