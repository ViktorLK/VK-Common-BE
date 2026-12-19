namespace VK.Blocks.MultiTenancy.Authorization.Diagnostics.Internal;

/// <summary>
/// Constants for Multi-Tenancy Authorization diagnostics.
/// </summary>
internal static class MultiTenancyAuthorizationDiagnosticsConstants
{
    public static class Meters
    {
        public const string FeatureCheckCount = "multitenancy.authorization.feature_check.count";
    }

    public static class Tags
    {
        public const string VKResult = "result";
        public const string FeatureName = "feature_name";
        public const string TenantId = "tenant_id";
    }
}
