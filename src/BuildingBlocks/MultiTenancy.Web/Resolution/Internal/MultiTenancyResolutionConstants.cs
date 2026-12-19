namespace VK.Blocks.MultiTenancy.Web.Resolution.Internal;

/// <summary>
/// Constants used throughout the tenant resolution feature.
/// </summary>
public static class MultiTenancyResolutionConstants
{
    /// <summary>
    /// The default HTTP header name used to pass the Tenant ID.
    /// </summary>
    public const string HeaderName = "X-Tenant-Id";

    /// <summary>
    /// The default JWT claim type for the Tenant ID.
    /// </summary>
    public const string ClaimType = "tenant_id";

    /// <summary>
    /// The default query string parameter name for the Tenant ID.
    /// </summary>
    public const string QueryParameterName = "tenantId";

    /// <summary>
    /// The default domain template for subdomain-based tenant resolution.
    /// </summary>
    public const string DomainTemplate = "{tenant}.yourdomain.com";

    /// <summary>
    /// The placeholder used in domain templates.
    /// </summary>
    public const string TenantPlaceholder = "{tenant}";

    /// <summary>
    /// Problem details type URL for resolution failures.
    /// </summary>
    public const string ProblemDetailsType = "https://tools.ietf.org/html/rfc7807";

    /// <summary>
    /// Problem details title for resolution failure.
    /// </summary>
    public const string ProblemDetailsTitle = "Tenant Resolution Failed";

    /// <summary>
    /// The HttpContext.Items key used to store the source of the tenant resolution (e.g., Header, QueryString, Override).
    /// </summary>
    internal const string TenantSource = "VK_MultiTenancy_Source";

    /// <summary>
    /// Key-value used to identify internal resolution sources (impersonation).
    /// </summary>
    internal const string ImpersonationSource = "Override";
}
