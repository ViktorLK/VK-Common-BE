using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web.Resolution.Internal;

/// <summary>
/// Resolves the tenant identifier from the request host name using a template.
/// </summary>
internal sealed class DomainTenantResolver(
    VKMultiTenancyWebOptions options,
    IVKTenantStore tenantStore) : IVKTenantResolver
{
    private readonly VKMultiTenancyWebOptions _options = VKGuard.NotNull(options);
    private readonly IVKTenantStore _tenantStore = VKGuard.NotNull(tenantStore);

    /// <inheritdoc />
    public int Order => 300;

    /// <inheritdoc />
    public async ValueTask<VKTenantResolutionResult> ResolveAsync(
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        string? host = context.Request.Host.Host;
        if (string.IsNullOrWhiteSpace(host))
        {
            return VKTenantResolutionResult.Skip();
        }

        string? tenantSegment = ExtractTenantSegment(host);
        if (string.IsNullOrWhiteSpace(tenantSegment))
        {
            return VKTenantResolutionResult.Skip();
        }

        // Validate the extracted segment against the store to get the real Tenant ID
        VKResult<VKTenantInfo> result = await _tenantStore.GetByDomainAsync(tenantSegment, cancellationToken).ConfigureAwait(false);

        return result.IsSuccess
            ? VKTenantResolutionResult.Success(result.Value.Id.ToString())
            : VKTenantResolutionResult.Failure(result.FirstError);
    }

    private string? ExtractTenantSegment(string host)
    {
        ReadOnlySpan<char> hostSpan = host.AsSpan();
        ReadOnlySpan<char> templateSpan = _options.DomainTemplate.AsSpan();

        const string placeholder = MultiTenancyResolutionConstants.TenantPlaceholder;
        int placeholderIndex = _options.DomainTemplate.IndexOf(placeholder, StringComparison.OrdinalIgnoreCase);

        if (placeholderIndex < 0)
        {
            return null;
        }

        ReadOnlySpan<char> suffix = templateSpan[(placeholderIndex + placeholder.Length)..];

        if (!hostSpan.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        ReadOnlySpan<char> tenantSegment = hostSpan[..^suffix.Length];

        if (placeholderIndex > 0)
        {
            ReadOnlySpan<char> prefix = templateSpan[..placeholderIndex];
            if (tenantSegment.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                tenantSegment = tenantSegment[prefix.Length..];
            }
        }

        return tenantSegment.IsWhiteSpace() ? null : tenantSegment.ToString();
    }
}
