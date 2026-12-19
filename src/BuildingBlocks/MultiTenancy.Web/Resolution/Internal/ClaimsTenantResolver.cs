using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web.Resolution.Internal;

/// <summary>
/// Resolves the tenant identifier from the authenticated user's JWT claims.
/// </summary>
internal sealed class ClaimsTenantResolver(VKMultiTenancyWebOptions options) : IVKTenantResolver
{
    private readonly VKMultiTenancyWebOptions _options = VKGuard.NotNull(options);

    /// <inheritdoc />
    public int Order => 200;

    /// <inheritdoc />
    public ValueTask<VKTenantResolutionResult> ResolveAsync(
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        if (context.User.Identity?.IsAuthenticated == true)
        {
            string? tenantId = context.User.FindFirstValue(_options.TenantClaimType);
            if (!string.IsNullOrWhiteSpace(tenantId))
            {
                return ValueTask.FromResult(VKTenantResolutionResult.Success(tenantId));
            }
        }

        return ValueTask.FromResult(VKTenantResolutionResult.Skip());
    }
}
