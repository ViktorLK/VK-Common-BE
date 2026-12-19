using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent.Fixtures;

internal sealed class TestIntentTurnApplier<TIntent> : IVKIntentTurnApplier<TIntent>
    where TIntent : class
{
    private readonly List<VKIntentResult<TIntent>> _appliedResults = [];

    public IReadOnlyList<VKIntentResult<TIntent>> AppliedResults => _appliedResults;

    public Task<VKResult> ApplyAsync(
        VKPsycheContext context,
        VKIntentResult<TIntent> intentResult,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);
        VKGuard.NotNull(intentResult);
        cancellationToken.ThrowIfCancellationRequested();

        _appliedResults.Add(intentResult);
        context.SetState(new AppliedIntentMarker(typeof(TIntent).Name, intentResult.Source));
        return Task.FromResult(VKResult.Success());
    }
}
