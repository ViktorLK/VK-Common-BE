namespace VK.Blocks.AI.Synapse.EFCore;

/// <summary>
/// Shared credential protection and reference constants for EF Core-backed AI.Synapse BYOK storage.
/// </summary>
public static class VKAISynapseCredentialConstants
{
    /// <summary>
    /// Data Protection purpose string used to protect and unprotect tenant BYOK API keys.
    /// </summary>
    public const string ProtectorPurpose = "VK.AI.Synapse.APIKeys.v1";

    /// <summary>
    /// Credential reference prefix for database-backed tenant BYOK API keys.
    /// </summary>
    public const string DatabaseCredentialPrefix = "synapse-db:";
}
