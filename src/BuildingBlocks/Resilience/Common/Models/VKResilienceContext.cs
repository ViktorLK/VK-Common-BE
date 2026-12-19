using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Represents the execution context for a resilience operation.
/// Follows [AP.01], [CS.01], [CS.06].
/// </summary>
public sealed record VKResilienceContext
{
    private readonly StrongBox<int> _attemptCounter = new(0);

    /// <summary>
    /// Gets the unique operation key (e.g., "llm-turn", "http-client-call").
    /// </summary>
    public required string OperationKey { get; init; }

    /// <summary>
    /// Gets the distributed trace identifier if available.
    /// </summary>
    public string? TraceId { get; init; }

    /// <summary>
    /// Gets the tenant identifier for multi-tenant isolation.
    /// </summary>
    public string? TenantId { get; init; }

    /// <summary>
    /// Gets the logical operation name.
    /// </summary>
    public string? OperationName { get; init; }

    /// <summary>
    /// Gets the target connection or provider partition identifier, if specified.
    /// </summary>
    public string? ConnectionId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the operation is idempotent and safe to retry automatically.
    /// </summary>
    public bool IsIdempotent { get; init; } = true;

    /// <summary>
    /// Gets the optional cross-layer cap on total attempts across nested resilience pipelines and failover legs.
    /// </summary>
    public int? MaxTotalAttempts { get; init; }

    /// <summary>
    /// Gets the cumulative number of execution attempts recorded across shared context copies.
    /// </summary>
    public int TotalAttempts => Volatile.Read(ref _attemptCounter.Value);

    /// <summary>
    /// Gets a value indicating whether the shared attempt count has reached <see cref="MaxTotalAttempts"/>.
    /// </summary>
    public bool HasExceededMaxTotalAttempts => MaxTotalAttempts is { } max && TotalAttempts >= max;

    /// <summary>
    /// Gets or sets a server-suggested retry delay (e.g., parsed from HTTP Retry-After).
    /// </summary>
    public TimeSpan? RetryAfter { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the first chunk of a streaming response has been committed to the caller.
    /// </summary>
    public bool FirstChunkCommitted { get; set; }

    internal Action<string>? MidStreamFailureCallback { get; set; }

    /// <summary>
    /// Gets a dictionary of custom properties for the context.
    /// </summary>
    public IReadOnlyDictionary<string, object> Properties { get; init; } = new Dictionary<string, object>();

    /// <summary>
    /// Atomically increments the shared cross-layer attempt counter and returns the new attempt count.
    /// </summary>
    public int IncrementAttempts() => Interlocked.Increment(ref _attemptCounter.Value);

    /// <summary>
    /// Returns a copy of this context with the specified <see cref="ConnectionId"/>.
    /// </summary>
    public VKResilienceContext WithConnectionId(string? connectionId) =>
        this with { ConnectionId = connectionId };

    /// <summary>
    /// Returns a copy of this context with the specified <see cref="TenantId"/>.
    /// </summary>
    public VKResilienceContext WithTenantId(string? tenantId) =>
        this with { TenantId = tenantId };

    /// <summary>
    /// Returns a copy of this context with the specified <see cref="IsIdempotent"/> flag.
    /// </summary>
    public VKResilienceContext WithIdempotent(bool isIdempotent) =>
        this with { IsIdempotent = isIdempotent };

    /// <summary>
    /// Returns a copy of this context with the specified <see cref="MaxTotalAttempts"/> cap.
    /// </summary>
    public VKResilienceContext WithMaxTotalAttempts(int? maxTotalAttempts) =>
        this with { MaxTotalAttempts = maxTotalAttempts };

    /// <summary>
    /// Creates a new <see cref="VKResilienceContext"/> instance with standard parameters.
    /// </summary>
    public static VKResilienceContext Create(
        string operationKey,
        string? traceId = null,
        string? tenantId = null,
        string? operationName = null,
        IReadOnlyDictionary<string, object>? properties = null)
    {
        VKGuard.NotNullOrWhiteSpace(operationKey);

        return new VKResilienceContext
        {
            OperationKey = operationKey,
            TraceId = traceId,
            TenantId = tenantId,
            OperationName = operationName,
            Properties = properties ?? new Dictionary<string, object>()
        };
    }
}
