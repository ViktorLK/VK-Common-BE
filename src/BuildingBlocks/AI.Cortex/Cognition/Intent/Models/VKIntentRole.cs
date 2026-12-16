namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Infrastructure-level action roles that <c>AI.Cortex</c> interprets deterministically
/// without absorbing host-specific domain resolution (<c>OWN-CONTEXT-RESOLUTION</c>).
/// Explicitly declared underlying type : byte per AP.01 and VK1102.
/// </summary>
public enum VKIntentRole : byte
{
    /// <summary>
    /// Pass-through field; <c>AI.Cortex</c> stores it in <see cref="VKIntentResult{TIntent}"/> for host consumption.
    /// </summary>
    None = 0,

    /// <summary>
    /// Boolean reply gate; when false, indicates the turn should not generate an assistant reply.
    /// </summary>
    ReplyGate = 1,

    /// <summary>
    /// Boolean recall gate indicating whether downstream memory/knowledge retrieval is needed.
    /// </summary>
    RecallGate = 2,

    /// <summary>
    /// Boolean tool gate indicating whether external tool execution is needed.
    /// </summary>
    ToolGate = 3,

    /// <summary>
    /// Rewritten standalone search query cue for downstream retrieval.
    /// </summary>
    QueryCue = 4,

    /// <summary>
    /// Advisory <c>AI.Synapse</c> routing profile name for downstream model selection.
    /// </summary>
    RoutingProfile = 5
}
