using System.Text.Json.Nodes;
using EvoCompanion.Core.Config;

namespace EvoCompanion.Core.Tests.Fakes;

public sealed class FakeSettingsView : ISettingsView
{
    public int Version { get; private set; }

    public void BumpVersion() => Version++;

    public T Get<T>(string section) where T : class, new() => new();
}

public sealed class FakeSettingsWriter : ISettingsWriter
{
    public List<(string Section, string Key, JsonNode? Value)> Writes { get; } = [];

    public void SetCarValue(string section, string key, JsonNode? value)
    {
        Writes.Add((section, key, value));
    }
}
