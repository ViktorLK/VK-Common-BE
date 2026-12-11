using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Port for fast, native non-generative decision classification (<c>YesNo</c>, <c>Choice</c>, <c>Score</c>).
/// </summary>
public interface IVKDecisionEngine
{
    /// <summary>
    /// Evaluates a batch of decision questions against a shared input context.
    /// </summary>
    /// <param name="request">The decision batch request.</param>
    /// <param name="cancellationToken">A cancellation token for the asynchronous operation.</param>
    /// <returns>A <see cref="VKResult{T}"/> containing the batch answers or a typed failure.</returns>
    ValueTask<VKResult<VKDecisionResponse>> EvaluateAsync(
        VKDecisionRequest request,
        CancellationToken cancellationToken = default);
}
