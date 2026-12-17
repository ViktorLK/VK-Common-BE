namespace VK.Blocks.AI;

/// <summary>
/// Represents the normalized terminal outcome of an audited AI operation.
/// </summary>
public enum VKAIAuditOutcome : byte
{
    Succeeded = 0,
    Failed = 1,
    Cancelled = 2,
    BlockedByGuardrail = 3,
    ParseFailed = 4
}
