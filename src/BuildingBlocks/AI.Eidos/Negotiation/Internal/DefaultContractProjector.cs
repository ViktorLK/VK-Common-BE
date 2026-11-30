using System;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Negotiation.Internal;

/// <summary>
/// Projects response contracts strictly into provider-neutral schemas and prompt instructions ([EID-02]).
/// Vendor-specific schema translations live exclusively in AI.MEAI.{OpenAI|Google|Ollama}.
/// </summary>
internal sealed class DefaultContractProjector(
    IOptions<VKNegotiationOptions>? options = null) : IVKContractProjector
{
    private static readonly JsonSerializerOptions IndentedJsonOptions = new() { WriteIndented = true };

    private readonly VKNegotiationOptions _options = options?.Value ?? new VKNegotiationOptions();
    private readonly ConcurrentDictionary<string, string> _promptInstructionCache = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _promptInstructionOrder = new();
    private readonly ConcurrentDictionary<string, string> _projectedSchemaCache = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _projectedSchemaOrder = new();

    public string ProjectToIntermediateRepresentation(
        VKAIEidosResponseContract contract,
        VKAIEidosExpressionMode mode)
    {
        VKGuard.NotNull(contract);

        return mode switch
        {
            VKAIEidosExpressionMode.PromptJson => GetOrBuildPromptInstruction(contract),
            _ => contract.Schema.RawJsonSchema
        };
    }

    public VKChatArgs ApplyProjection(
        VKChatArgs chatArgs,
        VKAIEidosResponseContract contract,
        VKAIEidosExpressionMode mode)
    {
        VKGuard.NotNull(chatArgs);
        VKGuard.NotNull(contract);

        return mode switch
        {
            VKAIEidosExpressionMode.StructuredOutput => chatArgs with
            {
                ResponseSchema = GetOrBuildNeutralSchema(contract)
            },
            _ => chatArgs
        };
    }

    public string GetHeaderProtocolInstruction() => NegotiationConstants.StrictJsonProtocolContent;

    public string GetTailSchemaInstruction(VKAIEidosResponseContract contract)
    {
        VKGuard.NotNull(contract);
        return GetOrBuildPromptInstruction(contract);
    }

    private string GetOrBuildPromptInstruction(VKAIEidosResponseContract contract)
    {
        var cacheKey = $"{contract.ContractId}:{contract.Version}";
        if (_promptInstructionCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var instruction = BuildPromptInstruction(contract.Schema.RawJsonSchema);
        return SetBounded(_promptInstructionCache, _promptInstructionOrder, cacheKey, instruction);
    }

    private string GetOrBuildNeutralSchema(VKAIEidosResponseContract contract)
    {
        var cacheKey = $"{contract.ContractId}:{contract.Version}";
        if (_projectedSchemaCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var neutralSchema = CleanSchemaHeaders(contract.Schema.RawJsonSchema);
        return SetBounded(_projectedSchemaCache, _projectedSchemaOrder, cacheKey, neutralSchema);
    }

    private string SetBounded(
        ConcurrentDictionary<string, string> cache,
        ConcurrentQueue<string> order,
        string key,
        string value)
    {
        var maxEntries = Math.Max(1, _options.MaxCacheEntries);
        if (cache.TryAdd(key, value))
        {
            order.Enqueue(key);
            while (cache.Count > maxEntries && order.TryDequeue(out var oldestKey))
            {
                cache.TryRemove(oldestKey, out _);
            }
        }
        else
        {
            cache[key] = value;
        }

        return value;
    }

    private string BuildPromptInstruction(string rawJsonSchema)
    {
        var fewShotExample = string.Empty;
        if (_options.InjectPromptFewShotExample)
        {
            var exampleJson = SynthesizeExampleJson(rawJsonSchema);
            if (!string.IsNullOrWhiteSpace(exampleJson))
            {
                fewShotExample = $"\n{NegotiationConstants.ExampleFormatHeader}\n```json\n{exampleJson}\n```\n";
            }
        }

        return $"\n{NegotiationConstants.ResponseFormatHeader}\nYou MUST respond strictly in JSON format matching this schema:\n{rawJsonSchema}{fewShotExample}";
    }

    private static string? SynthesizeExampleJson(string rawJsonSchema)
    {
        if (string.IsNullOrWhiteSpace(rawJsonSchema))
        {
            return null;
        }

        try
        {
            var node = JsonNode.Parse(rawJsonSchema);
            if (node is JsonObject rootObj)
            {
                var exampleObj = GenerateExampleFromSchemaNode(rootObj);
                return exampleObj.ToJsonString(IndentedJsonOptions);
            }
        }
        catch (JsonException)
        {
            // Fallback on JSON parse error
        }

        return null;
    }

    private static JsonNode GenerateExampleFromSchemaNode(JsonObject schemaNode)
    {
        if (schemaNode.TryGetPropertyValue("oneOf", out var oneOfNode) && oneOfNode is JsonArray oneOfArr && oneOfArr.Count > 0)
        {
            if (oneOfArr[0] is JsonObject firstBranch)
            {
                return GenerateExampleFromSchemaNode(firstBranch);
            }
        }

        var result = new JsonObject();
        if (schemaNode.TryGetPropertyValue("properties", out var propsNode) && propsNode is JsonObject propsObj)
        {
            foreach (var (propName, propDefNode) in propsObj)
            {
                if (propDefNode is JsonObject propDef)
                {
                    result[propName] = SynthesizeValue(propDef);
                }
            }
        }

        return result;
    }

    private static JsonNode SynthesizeValue(JsonObject propDef)
    {
        if (propDef.TryGetPropertyValue("enum", out var enumNode) && enumNode is JsonArray enumArr && enumArr.Count > 0)
        {
            return enumArr[0]?.DeepClone() ?? JsonValue.Create("value");
        }

        var typeStr = propDef.TryGetPropertyValue("type", out var typeNode) && typeNode is JsonValue val && val.TryGetValue<string>(out var t) ? t : "string";

        return typeStr switch
        {
            "string" => JsonValue.Create("sample_value"),
            "number" => JsonValue.Create(0.0),
            "integer" => JsonValue.Create(1),
            "boolean" => JsonValue.Create(true),
            "array" => SynthesizeArray(propDef),
            "object" => GenerateExampleFromSchemaNode(propDef),
            _ => JsonValue.Create("sample_value")
        };
    }

    private static JsonArray SynthesizeArray(JsonObject propDef)
    {
        var arr = new JsonArray();
        if (propDef.TryGetPropertyValue("items", out var itemsNode) && itemsNode is JsonObject itemsObj)
        {
            arr.Add(SynthesizeValue(itemsObj));
        }
        return arr;
    }

    private static string CleanSchemaHeaders(string rawJsonSchema)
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

            root.Remove("$schema");
            root.Remove("$id");
            return root.ToJsonString();
        }
        catch (JsonException)
        {
            return rawJsonSchema;
        }
    }
}
