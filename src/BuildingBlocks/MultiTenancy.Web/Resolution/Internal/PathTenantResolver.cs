using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web.Resolution.Internal;

/// <summary>
/// Resolves the tenant ID from the request path (route data).
/// </summary>
internal sealed class PathTenantResolver(
    IVKTenantStore tenantStore,
    VKMultiTenancyWebOptions options) : IVKTenantResolver
{
    private readonly IVKTenantStore _tenantStore = VKGuard.NotNull(tenantStore);
    private readonly VKMultiTenancyWebOptions _options = VKGuard.NotNull(options);

    public int Order => 50;

    public async ValueTask<VKTenantResolutionResult> ResolveAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        var routeData = context.GetRouteData();
        if (routeData.Values.TryGetValue(_options.TenantRouteKey, out var value) && value is string tenantId && !string.IsNullOrWhiteSpace(tenantId))
        {
            if (!VKTenantId.TryParse(tenantId, null, out var parsedTenantId))
            {
                return VKTenantResolutionResult.Failure(VKMultiTenancyErrors.TenantNotFound);
            }

            // Validate via store
            var tenant = await _tenantStore.GetByIdAsync(parsedTenantId, cancellationToken).ConfigureAwait(false);
            if (tenant.IsSuccess && tenant.Value is not null)
            {
                return VKTenantResolutionResult.Success(tenant.Value.Id.ToString());
            }

            return VKTenantResolutionResult.Failure(VKMultiTenancyErrors.TenantNotFound);
        }

        return VKTenantResolutionResult.Skip();
    }
}
