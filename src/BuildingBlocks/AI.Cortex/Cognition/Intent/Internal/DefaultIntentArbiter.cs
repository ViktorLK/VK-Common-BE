using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Intent.Internal;

/// <summary>
/// Default implementation of <see cref="IVKIntentArbiter"/> selecting the primary candidate or default intent.
/// Follows AP.01 and CS.01.
/// </summary>
internal sealed class DefaultIntentArbiter : IVKIntentArbiter
{
    /// <inheritdoc />
    public Task<VKResult<VKIntentContext>> ArbitrateAsync(
        string input,
        VKIntentArbiterArgs args,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(input);
        VKGuard.NotNull(args);
        cancellationToken.ThrowIfCancellationRequested();

        var selected = args.Candidates.Count > 0 ? args.Candidates[0] : args.DefaultIntent;

        return Task.FromResult(VKResult.Success(new VKIntentContext
        {
            Intent = selected,
            Confidence = 1.0,
            ShouldRespond = true,
            RefinedInput = input,
            Source = "DefaultIntentArbiter"
        }));
    }
}
