using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;

namespace VK.Blocks.MultiTenancy.Web.Resolution.Internal;

/// <summary>
/// Allows administrative users to override the resolved tenant ID via a special header.
/// This resolver should always run first (Order = -100).
/// </summary>
internal sealed class OverrideTenantResolver(
    VKMultiTenancyOptions options,
    VKMultiTenancyWebOptions webOptions) : IVKTenantResolver
{
    private readonly VKMultiTenancyOptions _options = VKGuard.NotNull(options);
    private readonly VKMultiTenancyWebOptions _webOptions = VKGuard.NotNull(webOptions);

    /// <inheritdoc />
    public int Order => -100;

    /// <inheritdoc />
    public ValueTask<VKTenantResolutionResult> ResolveAsync(
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        if (!_options.EnableImpersonation)
        {
            return ValueTask.FromResult(VKTenantResolutionResult.Skip());
        }

        if (context.Request.Headers.TryGetValue(_webOptions.TenantHeaderName, out var values))
        {
            string? tenantId = values.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(tenantId))
            {
                // Mark the source as impersonation for security middleware downstream
                context.Items[MultiTenancyResolutionConstants.TenantSource] = MultiTenancyResolutionConstants.ImpersonationSource;

                return ValueTask.FromResult(VKTenantResolutionResult.Success(tenantId));
            }
        }

        return ValueTask.FromResult(VKTenantResolutionResult.Skip());
    }
}
