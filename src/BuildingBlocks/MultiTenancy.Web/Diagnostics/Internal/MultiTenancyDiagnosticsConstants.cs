namespace VK.Blocks.MultiTenancy.Web.Diagnostics.Internal;

/// <summary>
/// Constants for Multi-Tenancy.Web diagnostics.
/// </summary>
internal static class MultiTenancyDiagnosticsConstants
{
    public static readonly string SourceName = VKMultiTenancyWebBlock.Instance.ActivitySourceName;

    public const string ResolutionSuccessCounterName = "multitenancy.resolution.success.count";
    public const string ResolutionSuccessCounterDescription = "Number of successfully resolved tenants.";

    public const string ResolutionFailureCounterName = "multitenancy.resolution.failure.count";
    public const string ResolutionFailureCounterDescription = "Number of failed tenant resolutions.";

    public const string ResolutionDurationName = "multitenancy.resolution.duration";
    public const string ResolutionDurationDescription = "Time taken to resolve the tenant.";
    public const string ResolutionDurationUnit = "ms";

    public const string TagResolverType = "resolver_type";
    public const string TagTenantId = "tenant_id";
    public const string TagErrorType = "error_type";
    public const string TagErrorCode = "error_code";

    public const string TagValueNone = "none";
}
