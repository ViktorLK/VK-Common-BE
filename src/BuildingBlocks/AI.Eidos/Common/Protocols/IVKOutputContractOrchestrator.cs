using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Standalone cross-slice coordinator for pre-call contract preparation and post-call deterministic materialization.
/// Never performs LLM I/O or implicit retries.
/// </summary>
public interface IVKOutputContractOrchestrator
{
    Task<VKResult<VKAIEidosPreparationResult>> PrepareAsync(
        VKAIEidosRequestArgs requestArgs,
        VKChatArgs? chatArgs = null,
        CancellationToken cancellationToken = default);

    VKResult<VKMaterializationEnvelope<T>> Materialize<T>(
        string rawResponse,
        VKAIEidosResponseContract contract,
        VKAIEidosNegotiationResult? negotiation = null,
        VKMaterializationToleranceMode? toleranceMode = null) where T : class;

    VKResult<VKMaterializationEnvelope<object>> Materialize(
        string rawResponse,
        Type targetType,
        VKAIEidosResponseContract contract,
        VKAIEidosNegotiationResult? negotiation = null,
        VKMaterializationToleranceMode? toleranceMode = null);
}
