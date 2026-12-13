using System.Text.Json;
using System.Text.Json.Nodes;

namespace EvoCompanion.Core.Config;

public static class SettingsLayering
{
    public static JsonObject ToJsonObject<T>(T value) where T : class
    {
        var node = JsonSerializer.SerializeToNode(value, JsonConfigStore.DefaultOptions);
        return node as JsonObject ?? new JsonObject();
    }

    public static JsonObject DeepMerge(params JsonObject?[] layers)
    {
        var result = new JsonObject();
        for (var i = 0; i < layers.Length; i++)
        {
            var layer = layers[i];
            if (layer is null)
            {
                continue;
            }

            MergeInto(result, layer);
        }

        return result;
    }

    private static void MergeInto(JsonObject target, JsonObject source)
    {
        foreach (var kvp in source)
        {
            var key = kvp.Key;
            var srcVal = kvp.Value;

            if (srcVal is JsonObject srcObj && target[key] is JsonObject dstObj)
            {
                MergeInto(dstObj, srcObj);
            }
            else
            {
                // Arrays and scalars replace completely
                target[key] = srcVal?.DeepClone();
            }
        }
    }
}
