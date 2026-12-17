namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Resolves the effective <see cref="VKAIAuditCaptureLevel"/> and skip policy for an incoming audit record.
/// </summary>
public interface IVKAIAuditLevelResolver
{
    /// <summary>
    /// Determines whether the record should be skipped (e.g., to prevent self-audit loops).
    /// </summary>
    bool ShouldSkip(VKAIAuditRecord record);

    /// <summary>
    /// Resolves the effective capture level for the given audit record.
    /// </summary>
    VKAIAuditCaptureLevel ResolveLevel(VKAIAuditRecord record);
}
