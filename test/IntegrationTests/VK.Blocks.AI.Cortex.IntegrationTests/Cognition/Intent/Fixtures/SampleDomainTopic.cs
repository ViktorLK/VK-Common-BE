namespace VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent.Fixtures;

public enum SampleDomainTopic : byte
{
    [VKIntentChoice("General conversation or chitchat.")]
    General = 0,

    [VKIntentChoice("Billing, invoices, refunds, or subscription charges.")]
    Billing = 1,

    [VKIntentChoice("Technical troubleshooting, errors, or API bugs.")]
    TechnicalSupport = 2
}
