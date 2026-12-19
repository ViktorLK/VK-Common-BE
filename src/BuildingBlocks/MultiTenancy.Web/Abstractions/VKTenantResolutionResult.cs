using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web;

/// <summary>
/// Represents the tri-state outcome of an <see cref="IVKTenantResolver"/> execution in the resolution chain.
/// Follows AP.01.
/// </summary>
public abstract record VKTenantResolutionResult
{
    private VKTenantResolutionResult() { }

    /// <summary>
    /// Indicates the tenant was successfully resolved by this resolver.
    /// </summary>
    /// <param name="TenantId">The resolved tenant identifier string.</param>
    public sealed record Resolved(string TenantId) : VKTenantResolutionResult;

    /// <summary>
    /// Indicates the resolver skipped processing because the request did not match its strategy criteria (neutral pass-through).
    /// </summary>
    public sealed record Skipped : VKTenantResolutionResult;

    /// <summary>
    /// Indicates a fatal violation occurred (e.g. unauthorized strategy in production), terminating the pipeline immediately.
    /// </summary>
    public sealed record Failed : VKTenantResolutionResult
    {
        /// <summary>
        /// Gets the fatal error causing termination.
        /// </summary>
        public VKError Detail { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="Failed"/> record.
        /// </summary>
        public Failed(VKError detail)
        {
            Detail = VKGuard.NotNull(detail);
        }
    }

    private static readonly Skipped CachedSkipped = new();

    /// <summary>
    /// Gets a value indicating whether the tenant was successfully resolved.
    /// </summary>
    public bool IsResolved => this is Resolved;

    /// <summary>
    /// Gets a value indicating whether the resolver skipped.
    /// </summary>
    public bool IsSkipped => this is Skipped;

    /// <summary>
    /// Gets a value indicating whether the resolver encountered a fatal failure.
    /// </summary>
    public bool IsFailed => this is Failed;

    /// <summary>
    /// Synonym for <see cref="IsResolved"/> for compatibility.
    /// </summary>
    public bool IsSuccess => this is Resolved;

    /// <summary>
    /// Gets the resolved tenant ID if resolved, otherwise null.
    /// </summary>
    public string? Value => this is Resolved r ? r.TenantId : null;

    /// <summary>
    /// Gets the fatal error if failed, otherwise null.
    /// </summary>
    public VKError? Error => this is Failed f ? f.Detail : null;

    /// <summary>
    /// Synonym for <see cref="Error"/> for compatibility.
    /// </summary>
    public VKError? FirstError => Error;

    /// <summary>
    /// Creates a successful resolution result.
    /// </summary>
    public static VKTenantResolutionResult Success(string tenantId)
    {
        VKGuard.NotNullOrWhiteSpace(tenantId);
        return new Resolved(tenantId);
    }

    /// <summary>
    /// Creates a neutral skipped result indicating the chain should proceed to the next resolver.
    /// </summary>
    public static VKTenantResolutionResult Skip() => CachedSkipped;

    /// <summary>
    /// Creates a fatal failure result indicating the pipeline should immediately terminate.
    /// </summary>
    public static VKTenantResolutionResult Failure(VKError error)
    {
        VKGuard.NotNull(error);
        return new Failed(error);
    }

    /// <summary>
    /// Implicit conversion from a tenant string to a Resolved result.
    /// </summary>
    public static implicit operator VKTenantResolutionResult(string tenantId) => Success(tenantId);

    /// <summary>
    /// Implicit conversion from a legacy VKResult for backward compatibility in mocks.
    /// </summary>
    public static implicit operator VKTenantResolutionResult(VKResult<string> result)
    {
        if (result.IsSuccess)
        {
            return Success(result.Value!);
        }

        if (result.FirstError.Code == "MultiTenancy.ResolverSkipped" || result.FirstError.Code == "MultiTenancy.TenantNotFound")
        {
            return Skip();
        }

        return Failure(result.FirstError);
    }
}
