using System.Text.Json.Nodes;

namespace EvoCompanion.Core.Config;

public interface ISettingsWriter
{
    void SetCarValue(string section, string key, JsonNode? value);
}
