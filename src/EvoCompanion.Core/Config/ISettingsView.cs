namespace EvoCompanion.Core.Config;

public interface ISettingsView
{
    T Get<T>(string section) where T : class, new();
    int Version { get; }
}
