using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Cross-module processor seam separating structured output consumers from concrete structured output engines.
/// Follows [ARCH-02] and [AP.03].
/// </summary>
// [ARCH-02] [AP.03]
public interface IVKStructuredOutputProcessor
{
    /// <summary>
    /// Gets whether a concrete structured output processor provider is configured.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Prepares request-scoped chat arguments and optional prompt instructions prior to an LLM call.
    /// </summary>
    Task<VKResult<VKStructuredOutputPreparation>> PrepareAsync(
        VKStructuredOutputRequest request,
        VKChatArgs? chatArgs = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Extracts, validates, and materializes a structured output model from a raw LLM response.
    /// </summary>
    VKResult<VKStructuredOutputResult> Complete(
        string rawResponse,
        VKStructuredOutputPreparation preparation);
}
