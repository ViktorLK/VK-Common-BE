using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Top-level coarse-grained orchestrator for executing conversational dialogue turns.
/// Receives fully-resolved value objects (<see cref="VKChatTurnRequest"/>) from the App layer and encapsulates
/// pipeline weaving (AI.Psyche), structured result binding, resilience strategies, and idempotent echo persistence.
/// Follows CS.01, CS.03.
/// </summary>
public interface IVKChatTurnOrchestrator
{
    /// <summary>
    /// Processes a single dialogue turn returning a plain text result.
    /// </summary>
    Task<VKResult<VKChatTurnResult>> ProcessTurnAsync(
        VKChatTurnRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Processes a single dialogue turn streaming incremental deltas and returning the finalized result on the terminal chunk.
    /// </summary>
    async IAsyncEnumerable<VKResult<VKChatTurnStreamingChunk>> ProcessTurnStreamingAsync(
        VKChatTurnRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return VKResult.Failure<VKChatTurnStreamingChunk>(VKCortexErrors.StreamingNotSupported);
        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>
    /// Processes a single dialogue turn returning a strongly-typed structured DTO result via <see cref="IVKStructuredOutputProcessor"/>.
    /// </summary>
    /// <typeparam name="TDto">The expected DTO response type.</typeparam>
    Task<VKResult<VKChatTurnResult<TDto>>> ProcessTurnAsync<TDto>(
        VKChatTurnRequest request,
        CancellationToken cancellationToken = default) where TDto : class;

    /// <summary>
    /// Previews the woven prompt tapestry without executing the model call (WeaveOnly mode).
    /// </summary>
    Task<VKResult<VKPsycheResponse>> PreviewPromptAsync(
        VKChatTurnRequest request,
        CancellationToken cancellationToken = default);
}
