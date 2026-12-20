using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience.Common.Internal;

/// <summary>
/// Passthrough fallback implementation of <see cref="IVKResilienceExecutor"/>.
/// Directly executes delegates without applying resilience policies.
/// Follows [ARCH-05], [AP.01], [AP.03].
/// </summary>
internal sealed class NoOpResilienceExecutor : IVKResilienceExecutor
{
    /// <inheritdoc />
    public bool IsNoOp => true;

    public async Task<T> ExecuteAsync<T>(
        string pipelineName,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(action);
        cancellationToken.ThrowIfCancellationRequested();
        return await action(cancellationToken).ConfigureAwait(false);
    }

    public async Task<T> ExecuteAsync<T>(
        string pipelineName,
        Func<CancellationToken, ValueTask<T>> action,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(action);
        cancellationToken.ThrowIfCancellationRequested();
        return await action(cancellationToken).ConfigureAwait(false);
    }

    public async Task<VKResult<T>> ExecuteResultAsync<T>(
        string pipelineName,
        Func<CancellationToken, Task<VKResult<T>>> action,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(action);
        cancellationToken.ThrowIfCancellationRequested();
        return await action(cancellationToken).ConfigureAwait(false);
    }
}

