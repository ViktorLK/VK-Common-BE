using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Execution port for running operations through configured resilience pipelines.
/// Application and domain layers depend solely on this abstraction.
/// Follows [ARCH-02], [CS.02], [CS.03].
/// </summary>
public interface IVKResilienceExecutor
{
    /// <summary>
    /// Gets a value indicating whether this executor is a no-op fallback implementation.
    /// Used for zero-reflection startup validation per [AP.04] and [AP.06].
    /// </summary>
    bool IsNoOp => false;

    /// <summary>
    /// Executes the specified asynchronous action through the named resilience pipeline.
    /// Public Level 1 API returns Task&lt;T&gt; per [CS.03] to prevent consumer-side ValueTask hazards.
    /// </summary>
    Task<T> ExecuteAsync<T>(
        string pipelineName,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// High-performance overload accepting a ValueTask-based delegate, returning Task&lt;T&gt; per [CS.03].
    /// </summary>
    Task<T> ExecuteAsync<T>(
        string pipelineName,
        Func<CancellationToken, ValueTask<T>> action,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Directly executes an operation returning VKResult&lt;T&gt;, inspecting error types without throwing exceptions.
    /// </summary>
    Task<VKResult<T>> ExecuteResultAsync<T>(
        string pipelineName,
        Func<CancellationToken, Task<VKResult<T>>> action,
        CancellationToken cancellationToken = default);
}

