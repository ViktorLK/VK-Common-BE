using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Appraisal.Internal;

/// <summary>
/// Neutral no-op implementation of <see cref="IVKAppraisalEngine"/> returning an empty advisory appraisal
/// without external LLM invocation.
/// Follows AP.01, AP.03, and CS.01.
/// </summary>
internal sealed class NoOpAppraisalEngine : IVKAppraisalEngine
{
    /// <inheritdoc />
    public Task<VKResult<VKAppraisal>> AppraiseAsync(
        string input,
        VKIntentContext? intent = null,
        VKAppraisalArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(VKResult.Success(new VKAppraisal
        {
            Summary = string.Empty,
            Confidence = 0.0,
            Source = "NoOp"
        }));
    }
}
