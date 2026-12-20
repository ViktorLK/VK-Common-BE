using System;
using System.Threading;
using System.Threading.Tasks;
using Polly;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience.Common.Internal;

// [AP.01] sealed
internal sealed class CustomPolicyStrategy : ResilienceStrategy<VKResult>
{
    private readonly IVKResiliencePolicy _policy;

    public CustomPolicyStrategy(IVKResiliencePolicy policy)
    {
        _policy = VKGuard.NotNull(policy);
    }

    protected override async ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
        Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
        ResilienceContext context,
        TState state)
    {
        VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(context);
        PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);

        try
        {
            // [CS.03] ConfigureAwait(false)
            VKResult result = await adapter.InvokeCustomPolicyAsync(
                _policy,
                async (_, ct) =>
                {
                    Outcome<VKResult> innerOutcome = await callback(context, state).ConfigureAwait(false);
                    if (innerOutcome.Exception is { } ex)
                    {
                        throw ex;
                    }

                    return innerOutcome.Result!;
                },
                vkContext,
                context.CancellationToken).ConfigureAwait(false);

            return Outcome.FromResult(result);
        }
        catch (OperationCanceledException) when (ResilienceContextKeys.IsCallerCanceled(context) || context.CancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Outcome.FromException<VKResult>(ex);
        }
    }
}
