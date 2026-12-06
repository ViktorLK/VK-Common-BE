using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Negotiation.Internal;

/// <summary>
/// Projects response contracts strictly into provider-neutral <see cref="VKChatArgs.ResponseSchema"/> ([EID-02]).
/// Vendor-specific schema translations live exclusively in AI.MEAI.{OpenAI|Google|Ollama}.
/// </summary>
internal sealed class StructuredOutputProjector(
    VKNegotiationOptions options) : IVKExpressionModeProjector
{
    private const int MaxHeaderCleanDepth = 64;

    private readonly BoundedCache<string, string> _projectedSchemaCache =
        new(VKGuard.NotNull(options).MaxCacheEntries, StringComparer.Ordinal);

    public VKAIEidosExpressionMode Mode => VKAIEidosExpressionMode.StructuredOutput;

    public VKNegotiationProjection Project(VKChatArgs chatArgs, VKAIEidosResponseContract contract)
    {
        VKGuard.NotNull(chatArgs);
        VKGuard.NotNull(contract);

        return new VKNegotiationProjection
        {
            ProjectedChatArgs = chatArgs with
            {
                ResponseSchema = GetOrBuildNeutralSchema(contract)
            },
            HeaderInstruction = null,
            TailInstruction = null
        };
    }

    private string GetOrBuildNeutralSchema(VKAIEidosResponseContract contract)
    {
        var fingerprint = !string.IsNullOrWhiteSpace(contract.Schema.Fingerprint)
            ? contract.Schema.Fingerprint
            : SchemaFingerprint.Compute(contract.Schema.RawJsonSchema);
        var cacheKey = $"{contract.ContractId}:{contract.Version}:{fingerprint}";
        return _projectedSchemaCache.GetOrAdd(cacheKey, _ => CleanSchemaHeaders(contract.Schema.RawJsonSchema));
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

            CleanSchemaHeadersRecursive(root, depth: 0);
            return root.ToJsonString();
        }
        catch (JsonException)
        {
            return rawJsonSchema;
        }
    }

    private static void CleanSchemaHeadersRecursive(JsonNode node, int depth)
    {
        if (depth > MaxHeaderCleanDepth)
        {
            return;
        }

        if (node is JsonObject obj)
        {
            obj.Remove("$schema");
            obj.Remove("$id");

            foreach (var (_, child) in obj)
            {
                if (child is not null)
                {
                    CleanSchemaHeadersRecursive(child, depth + 1);
                }
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                if (item is not null)
                {
                    CleanSchemaHeadersRecursive(item, depth + 1);
                }
            }
        }
    }
}
