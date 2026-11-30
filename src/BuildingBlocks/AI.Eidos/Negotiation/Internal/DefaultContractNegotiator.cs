using System.Text.Json;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Negotiation.Internal;

internal sealed class DefaultContractNegotiator(
    IOptions<VKNegotiationOptions>? options = null) : IVKContractNegotiator
{
    private readonly VKNegotiationOptions _options = options?.Value ?? new VKNegotiationOptions();

    public VKAIEidosNegotiationResult Negotiate(
        VKAIEidosResponseContract contract,
        VKAIEidosProviderCapabilities capabilities,
        VKAIEidosExpressionMode? preferredMode = null)
    {
        VKGuard.NotNull(contract);
        VKGuard.NotNull(capabilities);

        var isComplex = IsComplexSchema(contract.Schema);

        VKAIEidosExpressionMode selectedMode = capabilities.StructuredOutputCapability switch
        {
            VKModelCapabilityState.Supported => ResolveSupportedMode(preferredMode, isComplex),
            VKModelCapabilityState.Unsupported => VKAIEidosExpressionMode.PromptJson,
            _ => preferredMode ?? (_options.PreferStructuredOutputWhenUnknown
                ? VKAIEidosExpressionMode.StructuredOutput
                : VKAIEidosExpressionMode.PromptJson)
        };

        return new VKAIEidosNegotiationResult
        {
            SelectedMode = selectedMode,
            Contract = contract,
            SystemPromptInstruction = selectedMode == VKAIEidosExpressionMode.PromptJson
                ? $"{NegotiationConstants.StrictJsonDirectivePrefix}{contract.Schema.RawJsonSchema}"
                : null
        };
    }

    private VKAIEidosExpressionMode ResolveSupportedMode(VKAIEidosExpressionMode? preferredMode, bool isComplex)
    {
        var mode = preferredMode ?? _options.DefaultPreferredMode;

        // For complex schemas, prevent degraded PromptJson when native structured output is known to be supported.
        if (isComplex && _options.DisallowPromptJsonForComplexSchemas && mode == VKAIEidosExpressionMode.PromptJson)
        {
            return VKAIEidosExpressionMode.StructuredOutput;
        }

        return mode;
    }

    private bool IsComplexSchema(VKAIEidosSchema schema)
    {
        if (schema.RequiredProperties.Count > _options.ComplexSchemaPropertyThreshold)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(schema.RawJsonSchema))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(schema.RawJsonSchema);
            var root = doc.RootElement;

            // Union discriminator contracts are complex
            if (root.TryGetProperty("oneOf", out _))
            {
                return true;
            }

            // Check for nested objects in properties
            if (root.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in props.EnumerateObject())
                {
                    if (prop.Value.TryGetProperty("type", out var typeElem))
                    {
                        var typeStr = typeElem.ValueKind == JsonValueKind.String ? typeElem.GetString() : null;
                        if (typeStr is "object" or "array")
                        {
                            return true;
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Fallback on JSON parse error
        }

        return false;
    }
}
