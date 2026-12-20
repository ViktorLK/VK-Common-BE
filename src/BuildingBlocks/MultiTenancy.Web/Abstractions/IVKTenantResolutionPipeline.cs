using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web;

/// <summary>
/// Defines a pipeline for resolving the current tenant from an HTTP request.
/// </summary>
public interface IVKTenantResolutionPipeline
{
    /// <summary>
    /// Executes all registered resolvers in order and returns the first successful result.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>A <see cref="VKResult{T}"/> from the first successful resolver, or a failure.</returns>
    ValueTask<VKResult<string>> ResolveAsync(
        HttpContext context,
        CancellationToken cancellationToken = default);
}
