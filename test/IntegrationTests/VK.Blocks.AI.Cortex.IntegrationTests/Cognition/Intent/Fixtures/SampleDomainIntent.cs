namespace VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent.Fixtures;

[VKIntentContract]
public sealed partial record SampleDomainIntent : IVKIntentContract<SampleDomainIntent>
{
    [VKIntentQuestion(
        VKIntentKind.YesNo,
        Role = VKIntentRole.ReplyGate,
        MinConfidence = 0.80,
        Instructions = "Answer yes if the message requires an assistant reply.")]
    public bool ShouldReply { get; init; } = true;

    [VKIntentQuestion(
        VKIntentKind.YesNo,
        Role = VKIntentRole.RecallGate,
        MinConfidence = 0.70,
        Instructions = "Answer yes if replying requires facts from memory or documentation.")]
    public bool NeedsRecall { get; init; }

    [VKIntentQuestion(
        VKIntentKind.Choice,
        MinConfidence = 0.75,
        Instructions = "Classify the domain topic of the user message.")]
    public SampleDomainTopic Topic { get; init; } = SampleDomainTopic.General;

    [VKIntentQuestion(
        VKIntentKind.Score,
        MinConfidence = 0.60,
        Instructions = "Score the urgency level of the user message.")]
    public SampleUrgencyLevel Urgency { get; init; } = SampleUrgencyLevel.Low;

    [VKIntentGenerate(
        Role = VKIntentRole.RoutingProfile,
        When = nameof(NeedsRecall),
        Instructions = "Suggest a routing profile name if specialized handling is needed.")]
    public string? RoutingProfile { get; init; }

    [VKIntentGenerate(
        Role = VKIntentRole.QueryCue,
        When = nameof(NeedsRecall),
        Instructions = "Rewrite the user message as a concise standalone search query.")]
    public string? QueryCue { get; init; }

    public static SampleDomainIntent Default { get; } = new();
}
