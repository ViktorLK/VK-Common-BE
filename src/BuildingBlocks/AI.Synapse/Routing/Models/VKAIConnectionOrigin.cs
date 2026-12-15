namespace VK.Blocks.AI.Synapse;

/// <summary>
/// Identifies the ownership and trust boundary of an AI connection channel.
/// </summary>
public enum VKAIConnectionOrigin : byte
{
    /// <summary>
    /// Tenant-owned BYOK connection. Credentials must come from tenant-scoped storage and never platform secrets.
    /// </summary>
    Tenant = 0,

    /// <summary>
    /// Platform-managed connection (e.g., free tier). Read-only for tenants, requires an allowlisted platform
    /// credential reference and an explicit quota policy.
    /// </summary>
    Platform = 1
}
