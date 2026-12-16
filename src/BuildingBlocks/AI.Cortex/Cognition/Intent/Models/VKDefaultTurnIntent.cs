namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Minimal, domain-agnostic default single-turn intent triage contract.
/// Contains only universal infrastructure triage signals (reply gate, recall gate, tool gate, query cue).
/// Host applications with domain-specific taxonomies should define their own <see cref="IVKIntentContract{TSelf}"/>.
/// Follows AP.01, ARCH-05, and BASE-06.
/// </summary>
[VKIntentContract]
public sealed partial record VKDefaultTurnIntent : IVKIntentContract<VKDefaultTurnIntent>
{
    /// <summary>
    /// Gets a value indicating whether the user message calls for an assistant reply.
    /// </summary>
    [VKIntentQuestion(
        VKIntentKind.YesNo,
        Role = VKIntentRole.ReplyGate,
        MinConfidence = 0.80,
        Instructions = "Answer yes if the user message calls for an assistant reply. Answer no only for pure acknowledgments or messages not directed at the assistant.")]
    public bool ShouldReply { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether replying requires facts from earlier conversations, memory, or knowledge.
    /// </summary>
    [VKIntentQuestion(
        VKIntentKind.YesNo,
        Role = VKIntentRole.RecallGate,
        MinConfidence = 0.70,
        Instructions = "Answer yes if replying requires facts from earlier conversations, long-term memory, or stored knowledge. Answer no for greetings or self-contained chat.")]
    public bool NeedsRecall { get; init; }

    /// <summary>
    /// Gets a value indicating whether fulfilling the message requires external tool or API execution.
    /// </summary>
    [VKIntentQuestion(
        VKIntentKind.YesNo,
        Role = VKIntentRole.ToolGate,
        MinConfidence = 0.70,
        Instructions = "Answer yes if fulfilling the message requires external tool, API, or computation execution.")]
    public bool NeedsTool { get; init; }

    /// <summary>
    /// Gets the concise standalone search query cue when <see cref="NeedsRecall"/> is true.
    /// </summary>
    [VKIntentGenerate(
        Role = VKIntentRole.QueryCue,
        When = nameof(NeedsRecall),
        Instructions = "Rewrite the user message as a concise standalone search query resolving pronouns from recent turns. Keep it brief and neutral.")]
    public string? QueryCue { get; init; }

    /// <summary>
    /// Gets the fail-open default intent instance.
    /// </summary>
    public static VKDefaultTurnIntent Default { get; } = new();
}
