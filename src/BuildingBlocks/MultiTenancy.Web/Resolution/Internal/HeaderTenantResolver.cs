using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web.Resolution.Internal;

/// <summary>
/// Resolves the tenant identifier from a configurable HTTP header.
/// </summary>
internal sealed class HeaderTenantResolver(
    IVKTenantStore tenantStore,
    VKMultiTenancyWebOptions options) : IVKTenantResolver
{
    private readonly IVKTenantStore _tenantStore = VKGuard.NotNull(tenantStore);
    private readonly VKMultiTenancyWebOptions _options = VKGuard.NotNull(options);

    /// <inheritdoc />
    public int Order => 100;

    /// <inheritdoc />
    public ValueTask<VKTenantResolutionResult> ResolveAsync(
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        if (context.Request.Headers.TryGetValue(_options.TenantHeaderName, out var values))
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
