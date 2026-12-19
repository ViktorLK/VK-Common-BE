using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Polly;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.Common.Internal;

// [AP.01] sealed
internal sealed class DefaultResiliencePipeline : IVKResiliencePipeline
{
    private readonly ReadOnlyCollection<IVKResiliencePolicy> _policies;
    private readonly ILogger<DefaultResiliencePipeline>? _logger;
    private readonly ResiliencePipeline<VKResult>? _pollyPipeline;

    public string PipelineName { get; }
    public IReadOnlyList<IVKResiliencePolicy> Policies => _policies;

    public DefaultResiliencePipeline(
        string pipelineName,
        IEnumerable<IVKResiliencePolicy> policies,
        TimeProvider? timeProvider = null,
        ILogger<DefaultResiliencePipeline>? logger = null)
    {
        PipelineName = VKGuard.NotNullOrWhiteSpace(pipelineName);
        _policies = new List<IVKResiliencePolicy>(VKGuard.NotNull(policies)).AsReadOnly();
        _logger = logger;

        if (_policies.Count > 0)
        {
            ResiliencePipelineBuilder<VKResult> builder = new()
            {
                // [CS.06] injected time source
                TimeProvider = timeProvider ?? TimeProvider.System
            };

            foreach (IVKResiliencePolicy policy in _policies)
            {
                if (policy is IPollyStrategyContributor contributor)
                {
                    contributor.Configure(builder);
                }
                else
                {
                    builder.AddStrategy(_ => new CustomPolicyStrategy(policy));
                }
            }

            _pollyPipeline = builder.Build();
        }
    }

    public async Task<VKResult> ExecuteAsync(
        Func<VKResilienceContext, CancellationToken, Task<VKResult>> action,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(action);
        cancellationToken.ThrowIfCancellationRequested();

        VKResilienceContext effectiveContext = context ?? VKResilienceContext.Create(PipelineName);

        using Activity? activity = StartPipelineActivity(effectiveContext);
        long startTimestamp = Stopwatch.GetTimestamp();

        if (_pollyPipeline is null)
        {
            try
            {
                // [CS.03] ConfigureAwait(false)
                VKResult directResult = await action(effectiveContext, cancellationToken).ConfigureAwait(false);
                RecordCompletion(effectiveContext, startTimestamp, directResult.IsSuccess, directResult.IsFailure ? directResult.FirstError : null);
                return directResult;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                RecordCompletion(effectiveContext, startTimestamp, success: false, error: null);
                throw;
            }
            catch (VKResilienceRejectedException ex)
            {
                RecordCompletion(effectiveContext, startTimestamp, success: false, error: ex.Error);
                return VKResult.Failure(ex.Error);
            }
            catch (Exception ex)
            {
                VKError error = VKResilienceErrors.CreateExecutionFailed(ex.Message);
                RecordCompletion(effectiveContext, startTimestamp, success: false, error: error);
                return VKResult.Failure(error);
            }
        }

        ResilienceContext pollyContext = ResilienceContextPool.Shared.Get(effectiveContext.OperationKey, cancellationToken);
        ResilienceContextKeys.SetExecutionState(pollyContext, effectiveContext, PollyResultAdapter.Void, cancellationToken);

        try
        {
            // [CS.03] ConfigureAwait(false)
            VKResult result = await _pollyPipeline.ExecuteAsync(
                static async (ctx, state) =>
                    await state.action(state.effectiveContext, ctx.CancellationToken).ConfigureAwait(false),
                pollyContext,
                (action, effectiveContext)).ConfigureAwait(false);

            RecordCompletion(effectiveContext, startTimestamp, result.IsSuccess, result.IsFailure ? result.FirstError : null);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            RecordCompletion(effectiveContext, startTimestamp, success: false, error: null);
            throw;
        }
        catch (VKResilienceRejectedException ex)
        {
            RecordCompletion(effectiveContext, startTimestamp, success: false, error: ex.Error);
            return VKResult.Failure(ex.Error);
        }
        catch (Exception ex)
        {
            VKError error = VKResilienceErrors.CreateExecutionFailed(ex.Message);
            RecordCompletion(effectiveContext, startTimestamp, success: false, error: error);
            return VKResult.Failure(error);
        }
        finally
        {
            ResilienceContextPool.Shared.Return(pollyContext);
        }
    }

    public async Task<VKResult<TResult>> ExecuteAsync<TResult>(
        Func<VKResilienceContext, CancellationToken, Task<VKResult<TResult>>> action,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(action);
        cancellationToken.ThrowIfCancellationRequested();

        VKResilienceContext effectiveContext = context ?? VKResilienceContext.Create(PipelineName);

        using Activity? activity = StartPipelineActivity(effectiveContext);
        long startTimestamp = Stopwatch.GetTimestamp();

        if (_pollyPipeline is null)
        {
            try
            {
                // [CS.03] ConfigureAwait(false)
                VKResult<TResult> directResult = await action(effectiveContext, cancellationToken).ConfigureAwait(false);
                RecordCompletion(effectiveContext, startTimestamp, directResult.IsSuccess, directResult.IsFailure ? directResult.FirstError : null);
                return directResult;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                RecordCompletion(effectiveContext, startTimestamp, success: false, error: null);
                throw;
            }
            catch (VKResilienceRejectedException ex)
            {
                RecordCompletion(effectiveContext, startTimestamp, success: false, error: ex.Error);
                return VKResult.Failure<TResult>(ex.Error);
            }
            catch (Exception ex)
            {
                VKError error = VKResilienceErrors.CreateExecutionFailed(ex.Message);
                RecordCompletion(effectiveContext, startTimestamp, success: false, error: error);
                return VKResult.Failure<TResult>(error);
            }
        }

        ResilienceContext pollyContext = ResilienceContextPool.Shared.Get(effectiveContext.OperationKey, cancellationToken);
        ResilienceContextKeys.SetExecutionState(pollyContext, effectiveContext, PollyResultAdapter.For<TResult>(), cancellationToken);

        try
        {
            // [CS.03] ConfigureAwait(false)
            VKResult rawResult = await _pollyPipeline.ExecuteAsync(
                static async (ctx, state) =>
                    await state.action(state.effectiveContext, ctx.CancellationToken).ConfigureAwait(false),
                pollyContext,
                (action, effectiveContext)).ConfigureAwait(false);

            VKResult<TResult> result = rawResult is VKResult<TResult> typed
                ? typed
                : VKResult.Failure<TResult>(rawResult.Errors);

            RecordCompletion(effectiveContext, startTimestamp, result.IsSuccess, result.IsFailure ? result.FirstError : null);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            RecordCompletion(effectiveContext, startTimestamp, success: false, error: null);
            throw;
        }
        catch (VKResilienceRejectedException ex)
        {
            RecordCompletion(effectiveContext, startTimestamp, success: false, error: ex.Error);
            return VKResult.Failure<TResult>(ex.Error);
        }
        catch (Exception ex)
        {
            VKError error = VKResilienceErrors.CreateExecutionFailed(ex.Message);
            RecordCompletion(effectiveContext, startTimestamp, success: false, error: error);
            return VKResult.Failure<TResult>(error);
        }
        finally
        {
            ResilienceContextPool.Shared.Return(pollyContext);
        }
    }

    public async Task<VKResult> ExecuteAsync(
        Func<CancellationToken, Task> action,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(action);

        return await ExecuteAsync(
            async (_, ct) =>
            {
                await action(ct).ConfigureAwait(false);
                return VKResult.Success();
            },
            context,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<VKResult<TResult>> ExecuteAsync<TResult>(
        Func<CancellationToken, Task<TResult>> action,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(action);

        return await ExecuteAsync(
            async (_, ct) =>
            {
                TResult val = await action(ct).ConfigureAwait(false);
                return VKResult.Success(val);
            },
            context,
            cancellationToken).ConfigureAwait(false);
    }

    public IAsyncEnumerable<VKResult<T>> ExecuteStreamingAsync<T>(
        Func<VKResilienceContext, CancellationToken, IAsyncEnumerable<VKResult<T>>> streamAction,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(streamAction);
        return ExecuteStreamingCoreAsync(streamAction, context, cancellationToken);
    }

    private async IAsyncEnumerable<VKResult<T>> ExecuteStreamingCoreAsync<T>(
        Func<VKResilienceContext, CancellationToken, IAsyncEnumerable<VKResult<T>>> streamAction,
        VKResilienceContext? context,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        VKResilienceContext effectiveContext = context ?? VKResilienceContext.Create(PipelineName);
        if (effectiveContext.FirstChunkCommitted)
        {
            _logger?.LogPipelineFailed(PipelineName, effectiveContext.OperationKey, VKResilienceErrors.StreamingAlreadyCommitted.Code, effectiveContext.TraceId);
            yield return VKResult.Failure<T>(VKResilienceErrors.StreamingAlreadyCommitted);
            yield break;
        }

        IAsyncEnumerator<VKResult<T>>? enumerator = null;

        try
        {
            var firstChunkResult = await ExecuteAsync<(IAsyncEnumerator<VKResult<T>>? Enumerator, VKResult<T>? FirstChunk)>(
                async (ctx, ct) =>
                {
                    if (ctx.FirstChunkCommitted)
                    {
                        return VKResult.Failure<(IAsyncEnumerator<VKResult<T>>?, VKResult<T>?)>(
                            VKResilienceErrors.StreamingAlreadyCommitted);
                    }

                    IAsyncEnumerator<VKResult<T>> attemptEnumerator = streamAction(ctx, ct).GetAsyncEnumerator(ct);
                    bool moved;
                    try
                    {
                        moved = await attemptEnumerator.MoveNextAsync().ConfigureAwait(false);
                    }
                    catch
                    {
                        await attemptEnumerator.DisposeAsync().ConfigureAwait(false);
                        throw;
                    }

                    if (!moved)
                    {
                        await attemptEnumerator.DisposeAsync().ConfigureAwait(false);
                        return VKResult.Success<(IAsyncEnumerator<VKResult<T>>?, VKResult<T>?)>((null, null));
                    }

                    VKResult<T> firstChunk = attemptEnumerator.Current;
                    if (firstChunk.IsFailure)
                    {
                        await attemptEnumerator.DisposeAsync().ConfigureAwait(false);
                        return VKResult.Failure<(IAsyncEnumerator<VKResult<T>>?, VKResult<T>?)>(firstChunk.Errors);
                    }

                    return VKResult.Success<(IAsyncEnumerator<VKResult<T>>?, VKResult<T>?)>((attemptEnumerator, firstChunk));
                },
                effectiveContext,
                cancellationToken).ConfigureAwait(false);

            if (firstChunkResult.IsFailure)
            {
                yield return VKResult.Failure<T>(firstChunkResult.Errors);
                yield break;
            }

            (enumerator, VKResult<T>? first) = firstChunkResult.Value;
            if (enumerator is null || first is null)
            {
                yield break;
            }

            effectiveContext.FirstChunkCommitted = true;
            yield return first;

            // Stream remaining chunks directly without mid-stream retry or failover
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                bool moved;
                VKResult<T>? midStreamFailure = null;
                try
                {
                    moved = await enumerator.MoveNextAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    effectiveContext.MidStreamFailureCallback?.Invoke(ex.Message);
                    _logger?.LogPipelineFailed(PipelineName, effectiveContext.OperationKey, VKResilienceErrors.StreamingAlreadyCommitted.Code, effectiveContext.TraceId);
                    midStreamFailure = VKResult.Failure<T>(VKResilienceErrors.StreamingAlreadyCommitted);
                    moved = false;
                }

                if (midStreamFailure is not null)
                {
                    yield return midStreamFailure;
                    yield break;
                }

                if (!moved)
                {
                    yield break;
                }

                VKResult<T> currentChunk = enumerator.Current;
                if (currentChunk.IsFailure)
                {
                    effectiveContext.MidStreamFailureCallback?.Invoke(currentChunk.FirstError.Description);
                    _logger?.LogPipelineFailed(PipelineName, effectiveContext.OperationKey, currentChunk.FirstError.Code, effectiveContext.TraceId);
                    yield return currentChunk;
                    yield break;
                }

                yield return currentChunk;
            }
        }
        finally
        {
            effectiveContext.MidStreamFailureCallback = null;
            if (enumerator is not null)
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private Activity? StartPipelineActivity(VKResilienceContext effectiveContext)
    {
        Activity? activity = ResilienceDiagnostics.StartActivity($"Pipeline.{PipelineName}");
        if (activity is not null)
        {
            activity.SetTag("resilience.pipeline.name", PipelineName);
            activity.SetTag("resilience.operation.key", effectiveContext.OperationKey);
            if (!string.IsNullOrEmpty(effectiveContext.TraceId))
            {
                activity.SetTag("trace.id", effectiveContext.TraceId);
            }
        }

        return activity;
    }

    private void RecordCompletion(
        VKResilienceContext context,
        long startTimestamp,
        bool success,
        VKError? error)
    {
        double durationMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
        ResilienceDiagnostics.RecordStrategyExecution(PipelineName, success);
        ResilienceDiagnostics.RecordPipelineDuration(PipelineName, durationMs, success);

        if (!success && error is not null)
        {
            _logger?.LogPipelineFailed(PipelineName, context.OperationKey, error.Code, context.TraceId);
        }
    }
}
