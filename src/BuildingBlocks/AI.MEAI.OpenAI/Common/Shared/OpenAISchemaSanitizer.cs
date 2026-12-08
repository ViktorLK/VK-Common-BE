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

    public static string SanitizeCompatible(string rawJsonSchema)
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

            SanitizeCompatibleObject(root, depth: 0);
            return root.ToJsonString();
        }
        catch (JsonException)
        {
            return rawJsonSchema;
        }
    }

    private static void SanitizeCompatibleObject(JsonObject obj, int depth)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        obj.Remove("$schema");
        obj.Remove("$id");
        obj.Remove("discriminator");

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
                    SanitizeCompatibleObject(propObj, depth + 1);
                }
            }
        }

        if (obj.TryGetPropertyValue("items", out var itemsNode) && itemsNode is JsonObject itemsObj)
        {
            SanitizeCompatibleObject(itemsObj, depth + 1);
        }

        SanitizeCompatibleBranchArray(obj, "anyOf", depth + 1);
        SanitizeCompatibleBranchArray(obj, "oneOf", depth + 1);
        SanitizeCompatibleBranchArray(obj, "allOf", depth + 1);
        SanitizeCompatibleDefinitions(obj, "$defs", depth + 1);
        SanitizeCompatibleDefinitions(obj, "definitions", depth + 1);
    }

    private static void SanitizeCompatibleBranchArray(JsonObject obj, string keyword, int depth)
    {
        if (obj.TryGetPropertyValue(keyword, out var branchNode) && branchNode is JsonArray branches)
        {
            foreach (var item in branches)
            {
                if (item is JsonObject branchObj)
                {
                    SanitizeCompatibleObject(branchObj, depth);
                }
            }
        }
    }

    private static void SanitizeCompatibleDefinitions(JsonObject obj, string keyword, int depth)
    {
        if (obj.TryGetPropertyValue(keyword, out var defsNode) && defsNode is JsonObject defs)
        {
            foreach (var (_, defVal) in defs)
            {
                if (defVal is JsonObject defObj)
                {
                    SanitizeCompatibleObject(defObj, depth);
                }
            }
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
        obj.Remove("default");
        obj.Remove("discriminator");

        // OpenAI Strict mode forbids sibling keywords alongside $ref.
        if (obj.TryGetPropertyValue("$ref", out var refNode) && refNode is not null)
        {
            var refClone = refNode.DeepClone();
            obj.Clear();
            obj["$ref"] = refClone;
            return;
        }

        // Translate JSON Schema oneOf to OpenAI-supported anyOf.
        if (obj.TryGetPropertyValue("oneOf", out var oneOfNode) && oneOfNode is JsonArray oneOfArr)
        {
            obj.Remove("oneOf");
            obj["anyOf"] = oneOfArr;
        }

        if (obj.TryGetPropertyValue("properties", out var propsNode) && propsNode is JsonObject props)
        {
            obj["additionalProperties"] = false;

            var existingRequired = new HashSet<string>(StringComparer.Ordinal);
            if (obj.TryGetPropertyValue("required", out var reqNode) && reqNode is JsonArray reqArr)
            {
                foreach (var item in reqArr)
                {
                    if (item is JsonValue jv && jv.TryGetValue<string>(out var reqName))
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
                    SanitizeObject(propObj, depth + 1);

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
            SanitizeObject(itemsObj, depth + 1);
        }

        SanitizeBranchArray(obj, "anyOf", depth + 1);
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

    private static void EnsureNullableType(JsonObject propObj)
    {
        if (propObj.TryGetPropertyValue("$ref", out var refNode) && refNode is not null)
        {
            var refClone = refNode.DeepClone();
            propObj.Clear();
            propObj["anyOf"] = new JsonArray
            {
                new JsonObject { ["$ref"] = refClone },
                new JsonObject { ["type"] = "null" }
            };
            return;
        }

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
                var hasNull = arr.Any(x => x is JsonValue jv && jv.TryGetValue<string>(out var s) &&
                                           string.Equals(s, "null", StringComparison.OrdinalIgnoreCase));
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
                t is JsonValue tjv &&
                tjv.TryGetValue<string>(out var ts) &&
                string.Equals(ts, "null", StringComparison.OrdinalIgnoreCase));
            if (!hasNull)
            {
                anyOfArr.Add(new JsonObject { ["type"] = "null" });
            }
        }
    }
}
