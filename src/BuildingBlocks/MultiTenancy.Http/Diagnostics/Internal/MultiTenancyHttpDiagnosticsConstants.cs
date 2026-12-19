namespace VK.Blocks.MultiTenancy.Http.Diagnostics.Internal;

/// <summary>
/// Defines constants for the Multi-Tenancy HTTP diagnostics.
/// Follows OpenTelemetry semantic conventions.
/// </summary>
internal static class MultiTenancyHttpDiagnosticsConstants
{
    public const string ServiceName = "VKBlocks.MultiTenancy.Http";

    public static class Meters
    {
        public const string PropagationCount = "vkblocks.multitenancy.http.propagation.count";
    }

    public static class Tags
    {
        public const string TenantId = "tenant_id";
        public const string RequestUri = "request_uri";
    }
}
