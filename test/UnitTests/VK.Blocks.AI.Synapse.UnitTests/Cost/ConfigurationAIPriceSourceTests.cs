using System;
using System.Collections.Generic;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Cost.Internal;

namespace VK.Blocks.AI.Synapse.UnitTests.Cost;

public sealed class ConfigurationAIPriceSourceTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public void GetPricing_WhenBlankOrNoCustomPricing_ReturnsNull()
    {
        var source = new ConfigurationAIPriceSource(new VKCostOptions { CustomPricing = [] }, TimeProvider.System);

        source.GetPricing("", "gpt-4o").Should().BeNull();
        source.GetPricing("OpenAI", " ").Should().BeNull();
        source.GetPricing("OpenAI", "gpt-4o").Should().BeNull();
    }

    [Fact]
    public void GetPricing_SelectsMostRecentEffectivePricingIgnoringFutureEntries()
    {
        var now = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var options = new VKCostOptions
        {
            CustomPricing = new List<VKModelPricing>
            {
                new() { Provider = "OpenAI", ModelId = "gpt-4o", CostPer1KInputTokens = 5.0m, CostPer1KOutputTokens = 15.0m, EffectiveFrom = null },
                new() { Provider = "openai", ModelId = "GPT-4O", CostPer1KInputTokens = 3.0m, CostPer1KOutputTokens = 10.0m, EffectiveFrom = new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero) },
                new() { Provider = "OpenAI", ModelId = "gpt-4o", CostPer1KInputTokens = 1.0m, CostPer1KOutputTokens = 4.0m, EffectiveFrom = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero) }
            }
        };

        var source = new ConfigurationAIPriceSource(options, new FixedTimeProvider(now));

        var current = source.GetPricing("OPENAI", "gpt-4o");
        current.Should().NotBeNull();
        current!.CostPer1KInputTokens.Should().Be(3.0m);

        var future = source.GetPricing("OpenAI", "gpt-4o", asOf: new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero));
        future.Should().NotBeNull();
        future!.CostPer1KInputTokens.Should().Be(1.0m);

        var early = source.GetPricing("OpenAI", "gpt-4o", asOf: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        early.Should().NotBeNull();
        early!.CostPer1KInputTokens.Should().Be(5.0m);
    }
}
