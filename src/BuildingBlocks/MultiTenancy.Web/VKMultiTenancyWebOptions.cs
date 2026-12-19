using System.Diagnostics.CodeAnalysis;
using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Web;

/// <summary>
/// Configuration options for the MultiTenancy.Web module.
/// </summary>
[VKOptions]
public sealed partial record VKMultiTenancyWebOptions : IVKBlockOptions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="VKMultiTenancyWebOptions"/> class.
    /// </summary>
    [SetsRequiredMembers]
    public VKMultiTenancyWebOptions() { }

            /// <summary>
    /// Gets or sets the HTTP header name used for tenant resolution.
    /// Default is <c>"X-Tenant-Id"</c>.
    /// </summary>
    public string TenantHeaderName { get; init; } = "X-Tenant-Id";

    /// <summary>
    /// Gets or sets the route data key used for tenant resolution.
    /// Default is <c>"tenantId"</c>.
    /// </summary>
    public string TenantRouteKey { get; init; } = "tenantId";

    /// <summary>
    /// Gets or sets the query string parameter name used for tenant resolution.
    /// Default is <c>"tenantId"</c>.
    /// </summary>
    public string TenantQueryKey { get; init; } = "tenantId";

    /// <summary>
    /// Gets or sets the preferred resolution strategy.
    /// Default is <see cref="VKResolutionStrategy.Header"/>.
    /// </summary>
    public VKResolutionStrategy Strategy { get; init; } = VKResolutionStrategy.Header;

    /// <summary>
    /// Gets or sets the JWT claim type used for tenant resolution.
    /// Default is <c>"tenant_id"</c>.
    /// </summary>
    public string TenantClaimType { get; init; } = "tenant_id";

    /// <summary>
    /// Gets or sets the domain template used by the Domain resolver.
    /// Default is <c>"{tenant}.yourdomain.com"</c>.
    /// </summary>
    public string DomainTemplate { get; init; } = "{tenant}.yourdomain.com";
}
