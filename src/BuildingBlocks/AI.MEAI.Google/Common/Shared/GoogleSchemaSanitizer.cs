using System.Text.Json;
using System.Text.Json.Nodes;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

/// <summary>
/// Translates provider-neutral JSON Schemas into Gemini <c>responseJsonSchema</c>-compatible form
/// (<c>OWN-PROVIDER-TRANSLATION</c>).
/// </summary>
internal static class GoogleSchemaSanitizer
{
    private const int MaxDepth = 64;

    public static string Sanitize(string rawJsonSchema)
    {
        if (string.IsNullOrWhiteSpace(rawJsonSchema))
        {
            return rawJsonSchema;
        }

        try
        {
            var node = JsonNode.Parse(rawJsonSchema);
            if (node is not JsonObject root)
            {
                return rawJsonSchema;
            }

            SanitizeObject(root, depth: 0);
            return root.ToJsonString();
        }
        catch (JsonException)
        {
            return rawJsonSchema;
        }
    }

    private static void SanitizeObject(JsonObject obj, int depth)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        obj.Remove("$schema");
        obj.Remove("$id");
        obj.Remove("discriminator");

        // Gemini responseJsonSchema supports anyOf unions cleanly without OpenAPI discriminator metadata.
        if (obj.TryGetPropertyValue("oneOf", out var oneOfNode) &&
            oneOfNode is JsonArray oneOfArr &&
            !obj.ContainsKey("anyOf"))
        {
            obj.Remove("oneOf");
            obj["anyOf"] = oneOfArr;
        }

        if (obj.TryGetPropertyValue("properties", out var propsNode) && propsNode is JsonObject props)
        {
            foreach (var (_, propVal) in props)
            {
                if (propVal is JsonObject propObj)
                {
                    SanitizeObject(propObj, depth + 1);
                }
            }
        }

        if (obj.TryGetPropertyValue("items", out var itemsNode) && itemsNode is JsonObject itemsObj)
        {
            SanitizeObject(itemsObj, depth + 1);
        }

        SanitizeBranchArray(obj, "anyOf", depth + 1);
        SanitizeBranchArray(obj, "oneOf", depth + 1);
        SanitizeBranchArray(obj, "allOf", depth + 1);
        SanitizeDefinitions(obj, "$defs", depth + 1);
        SanitizeDefinitions(obj, "definitions", depth + 1);
    }

    private static void SanitizeBranchArray(JsonObject obj, string keyword, int depth)
    {
        if (obj.TryGetPropertyValue(keyword, out var branchNode) && branchNode is JsonArray branches)
        {
            foreach (var item in branches)
            {
                if (item is JsonObject branchObj)
                {
                    SanitizeObject(branchObj, depth);
                }
            }
        }
    }

    private static void SanitizeDefinitions(JsonObject obj, string keyword, int depth)
    {
        if (obj.TryGetPropertyValue(keyword, out var defsNode) && defsNode is JsonObject defs)
        {
            foreach (var (_, defVal) in defs)
            {
                if (defVal is JsonObject defObj)
                {
                    SanitizeObject(defObj, depth);
                }
            }
        }
    }
}
