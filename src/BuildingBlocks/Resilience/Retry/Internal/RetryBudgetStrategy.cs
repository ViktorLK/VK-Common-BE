using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Polly;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.Retry.Internal;

// [AP.01] sealed
internal sealed class RetryBudgetStrategy : ResilienceStrategy<VKResult>
{
    private readonly IVKRetryBudget _retryBudget;
    private readonly ResiliencePropertyKey<StrongBox<bool>> _exhaustedKey;

    public RetryBudgetStrategy(
        IVKRetryBudget retryBudget,
        ResiliencePropertyKey<StrongBox<bool>> exhaustedKey)
    {
        _retryBudget = VKGuard.NotNull(retryBudget);
        _exhaustedKey = exhaustedKey;
    }

    protected override async ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
        Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
        ResilienceContext context,
        TState state)
    {
        VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(context);
        PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);

        _retryBudget.RecordRequest(vkContext.OperationKey);

        StrongBox<bool> exhaustedBox = new(false);
        context.Properties.Set(_exhaustedKey, exhaustedBox);

        // [CS.03] ConfigureAwait(false)
        Outcome<VKResult> outcome = await callback(context, state).ConfigureAwait(false);

        if (exhaustedBox.Value)
        {
            ResilienceDiagnostics.RecordRejection("retry_budget");
            ResilienceDiagnostics.RecordStrategyExecution("retry", false);
            return Outcome.FromResult(adapter.CreateFailure(VKResilienceErrors.RetryBudgetExhausted));
        }

        return outcome;
    }
}
