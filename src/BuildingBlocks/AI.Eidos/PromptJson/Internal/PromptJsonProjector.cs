using System;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.PromptJson.Internal;

/// <summary>
/// Projects response contracts into minimal prompt-level JSON instructions for explicit <c>PromptJson</c> opt-in.
/// </summary>
internal sealed class PromptJsonProjector(
    IOptions<VKPromptJsonOptions> options) : IVKExpressionModeProjector
{
    private readonly BoundedCache<string, string> _promptInstructionCache =
        new(VKGuard.NotNull(options).Value.MaxCacheEntries, StringComparer.Ordinal);

    public VKAIEidosExpressionMode Mode => VKAIEidosExpressionMode.PromptJson;

    public VKNegotiationProjection Project(VKChatArgs chatArgs, VKAIEidosResponseContract contract)
    {
        VKGuard.NotNull(chatArgs);
        VKGuard.NotNull(contract);

        return new VKNegotiationProjection
        {
            ProjectedChatArgs = chatArgs with
            {
                ResponseSchema = null
            },
            HeaderInstruction = PromptJsonConstants.StrictJsonProtocolContent,
            TailInstruction = GetOrBuildPromptInstruction(contract)
        };
    }

    private string GetOrBuildPromptInstruction(VKAIEidosResponseContract contract)
    {
        var fingerprint = !string.IsNullOrWhiteSpace(contract.Schema.Fingerprint)
            ? contract.Schema.Fingerprint
            : SchemaFingerprint.Compute(contract.Schema.RawJsonSchema);
        var cacheKey = $"{contract.ContractId}:{contract.Version}:{fingerprint}";
        return _promptInstructionCache.GetOrAdd(cacheKey, _ => BuildPromptInstruction(contract.Schema.RawJsonSchema));
    }

    private static string BuildPromptInstruction(string rawJsonSchema)
        => $"\n{PromptJsonConstants.ResponseFormatHeader}\nYou MUST respond strictly in JSON format matching this schema:\n{rawJsonSchema}";
}
