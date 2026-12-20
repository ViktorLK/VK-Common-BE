using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.Common.Internal;

/// <summary>
/// Production implementation of <see cref="IVKResilienceExecutor"/> resolving named pipelines exclusively from
/// <see cref="IVKPolicyRegistry"/> with fallback to the default pipeline.
/// Follows [ARCH-02], [ARCH-05], [AP.01], [CS.01], [CS.03], [OR.01].
/// </summary>
internal sealed class DefaultResilienceExecutor : IVKResilienceExecutor
{
    private readonly IVKPolicyRegistry _policyRegistry;
    private readonly ILogger<DefaultResilienceExecutor>? _logger;

    public DefaultResilienceExecutor(
        IVKPolicyRegistry policyRegistry,
        ILogger<DefaultResilienceExecutor>? logger = null)
    {
        _policyRegistry = VKGuard.NotNull(policyRegistry);
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<T> ExecuteAsync<T>(
        string pipelineName,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(pipelineName);
        VKGuard.NotNull(action);
        cancellationToken.ThrowIfCancellationRequested();

        if (TryResolveVKPipeline(pipelineName, out IVKResiliencePipeline? vkPipeline))
        {
            return await ExecuteViaVKPipelineAsync(pipelineName, vkPipeline, action, cancellationToken).ConfigureAwait(false);
        }

        return await action(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<T> ExecuteAsync<T>(
        string pipelineName,
        Func<CancellationToken, ValueTask<T>> action,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(pipelineName);
        VKGuard.NotNull(action);
        cancellationToken.ThrowIfCancellationRequested();

        if (TryResolveVKPipeline(pipelineName, out IVKResiliencePipeline? vkPipeline))
        {
            return await ExecuteViaVKPipelineAsync(
                pipelineName,
                vkPipeline,
                async ct => await action(ct).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
        }

        return await action(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<VKResult<T>> ExecuteResultAsync<T>(
        string pipelineName,
        Func<CancellationToken, Task<VKResult<T>>> action,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(pipelineName);
        VKGuard.NotNull(action);
        cancellationToken.ThrowIfCancellationRequested();

        if (TryResolveVKPipeline(pipelineName, out IVKResiliencePipeline? vkPipeline))
        {
            VKResilienceContext context = VKResilienceContext.Create(
                operationKey: pipelineName,
                traceId: Activity.Current?.TraceId.ToString(),
                operationName: pipelineName);

            return await vkPipeline.ExecuteAsync((_, ct) => action(ct), context, cancellationToken).ConfigureAwait(false);
        }

        return await action(cancellationToken).ConfigureAwait(false);
    }

    private async Task<T> ExecuteViaVKPipelineAsync<T>(
        string pipelineName,
        IVKResiliencePipeline vkPipeline,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        VKResilienceContext context = VKResilienceContext.Create(
            operationKey: pipelineName,
            traceId: Activity.Current?.TraceId.ToString(),
            operationName: pipelineName);

        ExceptionDispatchInfo? lastActionException = null;

        VKResult<T> result = await vkPipeline.ExecuteAsync<T>(
            async (_, ct) =>
            {
                lastActionException = null;
                try
                {
                    T value = await action(ct).ConfigureAwait(false);
                    return VKResult.Success(value);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastActionException = ExceptionDispatchInfo.Capture(ex);
                    return VKResult.Failure<T>(VKResilienceErrors.CreateExecutionFailed(ex.Message));
                }
            },
            context,
            cancellationToken).ConfigureAwait(false);

        if (result.IsSuccess)
        {
            return result.Value!;
        }

        ThrowMappedRejectionOrOriginal(pipelineName, result.FirstError, lastActionException, context.TraceId);
        return default!;
    }

    private bool TryResolveVKPipeline(string pipelineName, [NotNullWhen(true)] out IVKResiliencePipeline? pipeline)
    {
        if (_policyRegistry.TryGetPipeline(pipelineName, out pipeline) && pipeline is not null)
        {
            return true;
        }

        if (_policyRegistry.TryGetPipeline(VKResiliencePipelines.Default, out pipeline) && pipeline is not null)
        {
            return true;
        }

        pipeline = null;
        return false;
    }

    [DoesNotReturn]
    private void ThrowMappedRejectionOrOriginal(
        string pipelineName,
        VKError error,
        ExceptionDispatchInfo? lastActionException,
        string? traceId)
    {
        _logger?.LogPipelineFailed(pipelineName, pipelineName, error.Code, traceId);

        if (error.Code == VKResilienceErrors.CircuitBreakerIsolated.Code)
        {
            throw new VKCircuitBrokenException(VKCircuitState.Isolated, error: error);
        }

        if (error.Code == VKResilienceErrors.CircuitBreakerOpen.Code)
        {
            throw new VKCircuitBrokenException(VKCircuitState.Open, error: error);
        }

        if (error.Code == VKResilienceErrors.Timeout.Code)
        {
            throw new VKTimeoutRejectedException(error: error);
        }

        if (error.Code == VKResilienceErrors.RateLimitExceeded.Code)
        {
            TimeSpan? retryAfter = null;
            if (error.Metadata is not null &&
                error.Metadata.TryGetValue("RetryAfterMs", out object? msObj) &&
                msObj is double ms)
            {
                retryAfter = TimeSpan.FromMilliseconds(ms);
            }

            throw new VKRateLimitRejectedException(retryAfter, error: error);
        }

        if (error.Code == VKResilienceErrors.BulkheadExceeded.Code ||
            error.Code == VKResilienceErrors.ConcurrencyRejected.Code)
        {
            throw new VKBulkheadRejectedException(error: error);
        }

        if (error.Code == VKResilienceErrors.RetryBudgetExhausted.Code ||
            error.Code == VKResilienceErrors.ChaosInjectedFault.Code)
        {
            throw new VKResilienceRejectedException(error);
        }

        if (lastActionException is not null)
        {
            lastActionException.Throw();
        }

        throw new VKResilienceRejectedException(error);
    }
}
