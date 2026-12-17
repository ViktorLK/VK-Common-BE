namespace VK.Blocks.AI;

/// <summary>
/// Identifies the logical origin of an audited AI operation to prevent self-audit loops.
/// </summary>
public enum VKAIAuditOrigin : byte
{
    Chat = 0,
    Evaluation = 1,
    Background = 2,
    Tool = 3,
    Other = 4
}
