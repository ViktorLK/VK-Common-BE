using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web;

/// <summary>
/// Defines a strategy for resolving the tenant identifier from an HTTP request.
/// Multiple resolvers can be registered and executed in priority order by
/// the resolution pipeline.
/// </summary>
public interface IVKTenantResolver
{
    /// <summary>
    /// Gets the execution order of this resolver.
    /// Lower values indicate higher priority (executed first).
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Attempts to resolve the tenant identifier from the given HTTP context.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>
    /// A <see cref="VKTenantResolutionResult"/> indicating resolved, skipped, or failed outcome.
    /// </returns>
    ValueTask<VKTenantResolutionResult> ResolveAsync(HttpContext context, CancellationToken cancellationToken = default);
}
