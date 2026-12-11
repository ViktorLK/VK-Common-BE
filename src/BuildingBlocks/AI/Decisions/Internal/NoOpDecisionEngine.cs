using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Decisions.Internal;

/// <summary>
/// Fallback <see cref="IVKDecisionEngine"/> registered by default when no provider engine is configured.
/// Always fails explicitly with <see cref="VKAIErrors.DecisionsNotConfigured"/> instead of silently succeeding.
/// </summary>
internal sealed class NoOpDecisionEngine : IVKDecisionEngine
{
    public ValueTask<VKResult<VKDecisionResponse>> EvaluateAsync(
        VKDecisionRequest request,
        CancellationToken cancellationToken = default)
        => ValueTask.FromResult(VKResult.Failure<VKDecisionResponse>(VKAIErrors.DecisionsNotConfigured));
}
