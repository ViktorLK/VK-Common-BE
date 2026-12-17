namespace VK.Blocks.AI;

/// <summary>
/// Tracks the structured output materialization status for downstream evaluation (e.g., AI.Probe).
/// </summary>
public enum VKStructuredParseStatus : byte
{
    None = 0,
    Succeeded = 1,
    Repaired = 2,
    Failed = 3
}
