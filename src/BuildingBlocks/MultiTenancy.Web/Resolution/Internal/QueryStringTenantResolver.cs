using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web.Resolution.Internal;

/// <summary>
/// Resolves the tenant identifier from a query string parameter.
/// ONLY allowed in non-production environments for testing/development.
/// </summary>
internal sealed class QueryStringTenantResolver(
    VKMultiTenancyWebOptions options,
    IHostEnvironment environment) : IVKTenantResolver
{
    private readonly VKMultiTenancyWebOptions _options = VKGuard.NotNull(options);
    private readonly IHostEnvironment _environment = VKGuard.NotNull(environment);

    /// <inheritdoc />
    public int Order => 500;

    /// <inheritdoc />
    public ValueTask<VKTenantResolutionResult> ResolveAsync(
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        // Security check: Only allow query string resolution in non-production environments
        if (_environment.IsProduction())
        {
            return ValueTask.FromResult(VKTenantResolutionResult.Failure(VKMultiTenancyErrors.ResolverNotAllowed));
        }

        if (context.Request.Query.TryGetValue(_options.TenantQueryKey, out var values))
        {
            string? tenantId = values.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(tenantId))
            {
                return ValueTask.FromResult(VKTenantResolutionResult.Success(tenantId));
            }
        }

        return ValueTask.FromResult(VKTenantResolutionResult.Skip());
    }
}
