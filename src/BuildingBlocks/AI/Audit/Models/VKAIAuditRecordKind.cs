namespace VK.Blocks.AI;

/// <summary>
/// Classifies the granularity of an audit record within a cognitive turn hierarchy.
/// </summary>
public enum VKAIAuditRecordKind : byte
{
    Turn = 0,
    ModelCall = 1,
    ToolCall = 2,
    Guardrail = 3
}
