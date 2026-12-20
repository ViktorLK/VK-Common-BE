using System;
using System.Collections.Generic;
using FluentAssertions;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Cost.Internal;
using Xunit;

namespace VK.Blocks.AI.Synapse.UnitTests.Cost;

/// <summary>
/// Unit tests for <see cref="DefaultAICostCalculator"/>.
/// Follows AP.01, CS.01, and DL.01.
/// </summary>
public sealed class DefaultAICostCalculatorTests
{
    private static DefaultAICostCalculator CreateCalculator(VKCostOptions options)
    {
        var priceSource = new ConfigurationAIPriceSource(options, TimeProvider.System);
        return new DefaultAICostCalculator(priceSource, options, TimeProvider.System);
    }

    [Fact]
    public void CalculateCost_WhenDisabled_ReturnsUnpriced()
    {
        // Arrange
        var options = new VKCostOptions { Enabled = false };
        var calculator = CreateCalculator(options);

        // Act
        var result = calculator.CalculateCost("OpenAI", VKAIModelIds.OpenAI.Gpt6Luna, 1000, 1000);

        // Assert
        result.IsPriced.Should().BeFalse();
        result.Amount.Should().Be(0m);
    }

    [Fact]
    public void CalculateCost_WithCustomPricing_CalculatesExpectedCost()
    {
        // Arrange
        var customPricing = new VKModelPricing
        {
            Provider = "OpenAI",
            ModelId = VKAIModelIds.OpenAI.Gpt6Luna,
            CostPer1KInputTokens = 0.005m,
            CostPer1KOutputTokens = 0.015m
        };

        var options = new VKCostOptions
        {
            Enabled = true,
            CustomPricing = new List<VKModelPricing> { customPricing }
        };
        var calculator = CreateCalculator(options);

        // Act
        var result = calculator.CalculateCost("OpenAI", VKAIModelIds.OpenAI.Gpt6Luna, 1000, 1000);

        // Assert
        result.IsPriced.Should().BeTrue();
        result.Amount.Should().Be(0.020m);
    }

    [Fact]
    public void CalculateCost_WithCachedAndReasoningTokens_AppliesDiscountedAndReasoningRates()
    {
        // Arrange
        var customPricing = new VKModelPricing
        {
            Provider = "Anthropic",
            ModelId = VKAIModelIds.Anthropic.ClaudeSonnet55,
            CostPer1KInputTokens = 0.010m,
            CostPer1KCachedTokens = 0.002m,
            CostPer1KOutputTokens = 0.020m,
            CostPer1KReasoningTokens = 0.030m
        };

        var options = new VKCostOptions
        {
            Enabled = true,
            CustomPricing = new List<VKModelPricing> { customPricing }
        };
        var calculator = CreateCalculator(options);

        // Act: 1000 input (500 cached -> 500 non-cached), 1000 output (500 reasoning -> 500 non-reasoning)
        var result = calculator.CalculateCost(
            "Anthropic",
            VKAIModelIds.Anthropic.ClaudeSonnet55,
            inputTokens: 1000,
            outputTokens: 1000,
            cachedTokens: 500,
            reasoningTokens: 500);

        // Assert: (0.5 * 0.010) + (0.5 * 0.002) + (0.5 * 0.020) + (0.5 * 0.030) = 0.005 + 0.001 + 0.010 + 0.015 = 0.031
        result.IsPriced.Should().BeTrue();
        result.Amount.Should().Be(0.031m);
    }

    [Fact]
    public void CalculateCost_WhenUnknownModel_ReturnsUnpriced()
    {
        // Arrange
        var options = new VKCostOptions { Enabled = true };
        var calculator = CreateCalculator(options);

        // Act
        var result = calculator.CalculateCost("UnknownProvider", "unknown-model", 1000, 1000);

        // Assert
        result.IsPriced.Should().BeFalse();
        result.Amount.Should().Be(0m);
    }
}
