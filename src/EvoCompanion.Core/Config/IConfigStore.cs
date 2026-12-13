namespace EvoCompanion.Core.Config;

public interface IConfigStore
{
    T Load<T>(string relativePath) where T : class, new();
    void Save<T>(string relativePath, T value) where T : class;
}
