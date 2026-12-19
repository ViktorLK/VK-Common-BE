using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience.Common.Internal;

/// <summary>
/// Provides typed result adaptation across a shared non-generic <see cref="Polly.ResiliencePipeline{TResult}"/> of <see cref="VKResult"/>.
/// </summary>
internal abstract class PollyResultAdapter
{
    public static PollyResultAdapter Void => VoidAdapter.Instance;

    public static PollyResultAdapter For<TResult>() => TypedAdapter<TResult>.Instance;

    public abstract bool IsTyped { get; }

    public abstract VKResult CreateFailure(VKError error);

    public abstract VKResult CreateFailure(IEnumerable<VKError> errors);

    public abstract VKResult? UnwrapFallbackResult(object? boxed);

    public abstract Task<VKResult> InvokeCustomPolicyAsync(
        IVKResiliencePolicy policy,
        Func<VKResilienceContext, CancellationToken, Task<VKResult>> next,
        VKResilienceContext context,
        CancellationToken cancellationToken);

    private sealed class VoidAdapter : PollyResultAdapter
    {
        public static readonly VoidAdapter Instance = new();

        public override bool IsTyped => false;

        public override VKResult CreateFailure(VKError error) => VKResult.Failure(error);

        public override VKResult CreateFailure(IEnumerable<VKError> errors) => VKResult.Failure(errors);

        public override VKResult? UnwrapFallbackResult(object? boxed) => boxed as VKResult;

        public override Task<VKResult> InvokeCustomPolicyAsync(
            IVKResiliencePolicy policy,
            Func<VKResilienceContext, CancellationToken, Task<VKResult>> next,
            VKResilienceContext context,
            CancellationToken cancellationToken) =>
            policy.ExecuteAsync(next, context, cancellationToken);
    }

    private sealed class TypedAdapter<TResult> : PollyResultAdapter
    {
        public static readonly TypedAdapter<TResult> Instance = new();

        public override bool IsTyped => true;

        public override VKResult CreateFailure(VKError error) => VKResult.Failure<TResult>(error);

        public override VKResult CreateFailure(IEnumerable<VKError> errors) => VKResult.Failure<TResult>(errors);

        public override VKResult? UnwrapFallbackResult(object? boxed) => boxed as VKResult<TResult>;

        public override async Task<VKResult> InvokeCustomPolicyAsync(
            IVKResiliencePolicy policy,
            Func<VKResilienceContext, CancellationToken, Task<VKResult>> next,
            VKResilienceContext context,
            CancellationToken cancellationToken)
        {
            // [CS.03] ConfigureAwait(false)
            VKResult<TResult> result = await policy.ExecuteAsync(
                async (ctx, ct) => (VKResult<TResult>)await next(ctx, ct).ConfigureAwait(false),
                context,
                cancellationToken).ConfigureAwait(false);

            return result;
        }
    }
}
