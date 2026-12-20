using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Defines the contract for executing actions through a composite resilience pipeline.
/// Follows [AP.01], [CS.01], [CS.03].
/// </summary>
public interface IVKResiliencePipeline
{
    /// <summary>
    /// Gets the unique pipeline name or identifier.
    /// </summary>
    string PipelineName { get; }

    /// <summary>
    /// Gets the ordered collection of policies configured in this pipeline.
    /// </summary>
    IReadOnlyList<IVKResiliencePolicy> Policies { get; }

    /// <summary>
    /// Executes the specified asynchronous action through the resilience pipeline.
    /// </summary>
    Task<VKResult> ExecuteAsync(
        Func<VKResilienceContext, CancellationToken, Task<VKResult>> action,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes the specified asynchronous action that returns a value through the resilience pipeline.
    /// </summary>
    Task<VKResult<TResult>> ExecuteAsync<TResult>(
        Func<VKResilienceContext, CancellationToken, Task<VKResult<TResult>>> action,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a standard exception-based asynchronous action through the resilience pipeline.
    /// </summary>
    Task<VKResult> ExecuteAsync(
        Func<CancellationToken, Task> action,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a standard exception-based asynchronous action that returns a value through the resilience pipeline.
    /// </summary>
    Task<VKResult<TResult>> ExecuteAsync<TResult>(
        Func<CancellationToken, Task<TResult>> action,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a streaming operation where acquiring the first chunk is protected by the resilience pipeline,
    /// and subsequent chunks stream directly without mid-stream retry or failover once the first chunk is committed.
    /// </summary>
    IAsyncEnumerable<VKResult<T>> ExecuteStreamingAsync<T>(
        Func<VKResilienceContext, CancellationToken, IAsyncEnumerable<VKResult<T>>> streamAction,
        VKResilienceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(streamAction);
        return ExecuteStreamingCoreAsync(this, streamAction, context, cancellationToken);
    }

    private static async IAsyncEnumerable<VKResult<T>> ExecuteStreamingCoreAsync<T>(
        IVKResiliencePipeline pipeline,
        Func<VKResilienceContext, CancellationToken, IAsyncEnumerable<VKResult<T>>> streamAction,
        VKResilienceContext? context,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        VKResilienceContext effectiveContext = context ?? VKResilienceContext.Create(pipeline.PipelineName);
        if (effectiveContext.FirstChunkCommitted)
        {
            yield return VKResult.Failure<T>(VKResilienceErrors.StreamingAlreadyCommitted);
            yield break;
        }

        IAsyncEnumerator<VKResult<T>>? enumerator = null;

        try
        {
            var firstChunkResult = await pipeline.ExecuteAsync<(IAsyncEnumerator<VKResult<T>>? Enumerator, VKResult<T>? FirstChunk)>(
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
                catch
                {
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

                yield return enumerator.Current;
            }
        }
        finally
        {
            if (enumerator is not null)
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
