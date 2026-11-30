using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Translates provider-neutral JSON Schemas into OpenAI / Azure OpenAI Strict Structured Output requirements
/// (<c>OWN-PROVIDER-TRANSLATION</c>).
/// </summary>
internal static class OpenAISchemaSanitizer
{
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

            SanitizeObject(root);
            return root.ToJsonString();
        }
        catch (JsonException)
        {
            return rawJsonSchema;
        }
    }

    private static void SanitizeObject(JsonObject obj)
    {
        obj.Remove("$schema");
        obj.Remove("$id");
        obj.Remove("default");

        if (obj.TryGetPropertyValue("properties", out var propsNode) && propsNode is JsonObject props)
        {
            obj["additionalProperties"] = false;

            var existingRequired = new HashSet<string>(StringComparer.Ordinal);
            if (obj.TryGetPropertyValue("required", out var reqNode) && reqNode is JsonArray reqArr)
            {
                foreach (var item in reqArr)
                {
                    if (item?.GetValue<string>() is string reqName)
                    {
                        existingRequired.Add(reqName);
                    }
                }
            }

            var newRequired = new JsonArray();
            foreach (var (propName, propVal) in props)
            {
                newRequired.Add(propName);

                if (propVal is JsonObject propObj)
                {
                    SanitizeObject(propObj);

                    // OpenAI strict mode requires all properties in 'required'; originally optional properties must allow null.
                    if (!existingRequired.Contains(propName))
                    {
                        EnsureNullableType(propObj);
                    }
                }
            }

            obj["required"] = newRequired;
        }

        if (obj.TryGetPropertyValue("items", out var itemsNode) && itemsNode is JsonObject itemsObj)
        {
            SanitizeObject(itemsObj);
        }

        SanitizeDefinitions(obj, "$defs");
        SanitizeDefinitions(obj, "definitions");
    }

    private static void SanitizeDefinitions(JsonObject obj, string keyword)
    {
        if (obj.TryGetPropertyValue(keyword, out var defsNode) && defsNode is JsonObject defs)
        {
            foreach (var (_, defVal) in defs)
            {
                if (defVal is JsonObject defObj)
                {
                    SanitizeObject(defObj);
                }
            }
        }
    }

    private static void EnsureNullableType(JsonObject propObj)
    {
        if (propObj.TryGetPropertyValue("type", out var typeNode))
        {
            if (typeNode is JsonValue val && val.TryGetValue<string>(out var typeStr))
            {
                if (!string.Equals(typeStr, "null", StringComparison.OrdinalIgnoreCase))
                {
                    propObj["type"] = new JsonArray { typeStr, "null" };
                }
            }
            else if (typeNode is JsonArray arr)
            {
                var hasNull = arr.Any(x => string.Equals(x?.GetValue<string>(), "null", StringComparison.OrdinalIgnoreCase));
                if (!hasNull)
                {
                    arr.Add("null");
                }
            }
        }
        else if (propObj.TryGetPropertyValue("anyOf", out var anyOfNode) && anyOfNode is JsonArray anyOfArr)
        {
            var hasNull = anyOfArr.Any(x =>
                x is JsonObject o &&
                o.TryGetPropertyValue("type", out var t) &&
                string.Equals(t?.GetValue<string>(), "null", StringComparison.OrdinalIgnoreCase));
            if (!hasNull)
            {
                anyOfArr.Add(new JsonObject { ["type"] = "null" });
            }
        }
    }
}
