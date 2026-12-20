namespace VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent.Fixtures;

public enum SampleUrgencyLevel : byte
{
    [VKIntentChoice("Low urgency informational request.")]
    Low = 0,

    [VKIntentChoice("Medium urgency standard support request.")]
    Medium = 1,

    [VKIntentChoice("High urgency production outage or critical blocker.")]
    High = 2
}
