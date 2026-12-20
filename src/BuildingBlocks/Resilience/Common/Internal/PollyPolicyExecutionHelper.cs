using System;
using System.Threading;
using System.Threading.Tasks;
using Polly;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience.Common.Internal;

/// <summary>
/// Executes standalone <see cref="IVKResiliencePolicy"/> calls through a pre-built <see cref="ResiliencePipeline{TResult}"/>.
/// </summary>
internal static class PollyPolicyExecutionHelper
{
    public static async Task<VKResult<T>> ExecuteAsync<T>(
        ResiliencePipeline<VKResult> pipeline,
        Func<VKResilienceContext, CancellationToken, Task<VKResult<T>>> action,
        VKResilienceContext context,
        CancellationToken cancellationToken)
    {
        VKGuard.NotNull(pipeline);
        VKGuard.NotNull(action);
        VKGuard.NotNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        ResilienceContext pollyContext = ResilienceContextPool.Shared.Get(context.OperationKey, cancellationToken);
        ResilienceContextKeys.SetExecutionState(pollyContext, context, PollyResultAdapter.For<T>(), cancellationToken);

        try
        {
            // [CS.03] ConfigureAwait(false)
            VKResult result = await pipeline.ExecuteAsync(
                static async (ctx, state) =>
                    await state.action(state.context, ctx.CancellationToken).ConfigureAwait(false),
                pollyContext,
                (action, context)).ConfigureAwait(false);

            return result is VKResult<T> typed
                ? typed
                : VKResult.Failure<T>(result.Errors);
        }
        finally
        {
            ResilienceContextPool.Shared.Return(pollyContext);
        }
    }

    public static async Task<VKResult> ExecuteAsync(
        ResiliencePipeline<VKResult> pipeline,
        Func<VKResilienceContext, CancellationToken, Task<VKResult>> action,
        VKResilienceContext context,
        CancellationToken cancellationToken)
    {
        VKGuard.NotNull(pipeline);
        VKGuard.NotNull(action);
        VKGuard.NotNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        ResilienceContext pollyContext = ResilienceContextPool.Shared.Get(context.OperationKey, cancellationToken);
        ResilienceContextKeys.SetExecutionState(pollyContext, context, PollyResultAdapter.Void, cancellationToken);

        try
        {
            // [CS.03] ConfigureAwait(false)
            return await pipeline.ExecuteAsync(
                static async (ctx, state) =>
                    await state.action(state.context, ctx.CancellationToken).ConfigureAwait(false),
                pollyContext,
                (action, context)).ConfigureAwait(false);
        }
        finally
        {
            ResilienceContextPool.Shared.Return(pollyContext);
        }
    }
}
