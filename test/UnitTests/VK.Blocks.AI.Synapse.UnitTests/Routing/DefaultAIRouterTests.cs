using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Routing.Internal;
using VK.Blocks.AI.Synapse.UnitTests.Builders;
using Xunit;

namespace VK.Blocks.AI.Synapse.UnitTests.Routing;

/// <summary>
/// Unit tests for <see cref="DefaultAIRouter"/>.
/// Follows AP.01, CS.01, CS.03, and DL.01.
/// </summary>
public sealed class DefaultAIRouterTests
{
    private readonly Mock<IVKAIProviderTracker> _trackerMock = new();
    private readonly Mock<IVKAIPriceSource> _priceSourceMock = new();
    private readonly Mock<IVKAIMetricsCollector> _metricsCollectorMock = new();

    public DefaultAIRouterTests()
    {
        // Default all connections to available
        _trackerMock.Setup(t => t.IsAvailable(It.IsAny<VKAIConnection>())).Returns(true);
    }

    private DefaultAIRouter CreateRouter(VKRoutingOptions? options = null) =>
        new(_trackerMock.Object, options ?? new VKRoutingOptions(), _priceSourceMock.Object, _metricsCollectorMock.Object);

    [Fact]
    public async Task ResolveCandidatesAsync_WhenPoolEmpty_ReturnsFailure()
    {
        // Arrange
        var router = CreateRouter();

        // Act
        var result = await router.ResolveCandidatesAsync(new VKAIRouteArgs(), [], CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKAISynapseErrors.NoAvailableProvider.Code);
    }

    [Fact]
    public async Task ResolveCandidatesAsync_WhenNoHealthyCandidates_ReturnsFailure()
    {
        // Arrange
        var router = CreateRouter();
        var conn = new VKAIConnectionBuilder().Build();
        _trackerMock.Setup(t => t.IsAvailable(conn)).Returns(false);

        // Act
        var result = await router.ResolveCandidatesAsync(new VKAIRouteArgs(), [conn], CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKAISynapseErrors.NoAvailableProvider.Code);
    }

    [Fact]
    public async Task ResolveCandidatesAsync_WithPriorityStrategy_OrdersByPreferredProviderAndModel()
    {
        // Arrange
        var router = CreateRouter(new VKRoutingOptions { Strategy = VKAIRoutingStrategy.Priority });

        var connOther = new VKAIConnectionBuilder()
            .WithId("conn-other")
            .WithProvider(VKAIProviderType.Anthropic)
            .Build();

        var connTarget = new VKAIConnectionBuilder()
            .WithId("conn-target")
            .WithProvider(VKAIProviderType.OpenAI)
            .WithModelId(VKAIModelIds.OpenAI.Gpt6Sol)
            .Build();

        var args = new VKAIRouteArgs
        {
            PreferredProvider = VKAIProviderType.OpenAI,
            PreferredModelId = VKAIModelIds.OpenAI.Gpt6Sol
        };

        // Act
        var result = await router.ResolveCandidatesAsync(args, [connOther, connTarget], CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value[0].Id.Should().Be("conn-target");
    }

    [Fact]
    public async Task ResolveCandidatesAsync_WithLowestCostStrategy_RanksCheaperModelsFirst()
    {
        // Arrange
        var router = CreateRouter(new VKRoutingOptions { Strategy = VKAIRoutingStrategy.LowestCost });

        var expensiveConn = new VKAIConnectionBuilder()
            .WithId("expensive")
            .WithProvider(VKAIProviderType.OpenAI)
            .WithModelId(VKAIModelIds.OpenAI.Gpt6Sol)
            .Build();

        var cheapConn = new VKAIConnectionBuilder()
            .WithId("cheap")
            .WithProvider(VKAIProviderType.OpenAI)
            .WithModelId(VKAIModelIds.OpenAI.Gpt6Luna)
            .Build();

        _priceSourceMock
            .Setup(p => p.GetPricing("OpenAI", VKAIModelIds.OpenAI.Gpt6Sol, It.IsAny<DateTimeOffset?>()))
            .Returns(new VKModelPricing
            {
                Provider = "OpenAI",
                ModelId = VKAIModelIds.OpenAI.Gpt6Sol,
                CostPer1KInputTokens = 0.010m,
                CostPer1KOutputTokens = 0.030m
            });
        _priceSourceMock
            .Setup(p => p.GetPricing("OpenAI", VKAIModelIds.OpenAI.Gpt6Luna, It.IsAny<DateTimeOffset?>()))
            .Returns(new VKModelPricing
            {
                Provider = "OpenAI",
                ModelId = VKAIModelIds.OpenAI.Gpt6Luna,
                CostPer1KInputTokens = 0.001m,
                CostPer1KOutputTokens = 0.002m
            });

        // Act
        var result = await router.ResolveCandidatesAsync(new VKAIRouteArgs(), [expensiveConn, cheapConn], CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value[0].Id.Should().Be("cheap");
        result.Value[1].Id.Should().Be("expensive");
    }

    [Fact]
    public async Task ResolveCandidatesAsync_WithWeightedStrategy_RanksHigherConcurrencyFirst()
    {
        // Arrange
        var router = CreateRouter(new VKRoutingOptions { Strategy = VKAIRoutingStrategy.Weighted });

        var connLow = new VKAIConnectionBuilder().WithId("low").WithMaxConcurrency(5).Build();
        var connHigh = new VKAIConnectionBuilder().WithId("high").WithMaxConcurrency(25).Build();

        // Act
        var result = await router.ResolveCandidatesAsync(new VKAIRouteArgs(), [connLow, connHigh], CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value[0].Id.Should().Be("high");
        result.Value[1].Id.Should().Be("low");
    }

    [Fact]
    public async Task ResolveCandidatesAsync_WithRoundRobinStrategy_RotatesCandidates()
    {
        // Arrange
        var router = CreateRouter(new VKRoutingOptions { Strategy = VKAIRoutingStrategy.RoundRobin });

        var connA = new VKAIConnectionBuilder().WithId("conn-a").Build();
        var connB = new VKAIConnectionBuilder().WithId("conn-b").Build();

        // Act
        var first = await router.ResolveCandidatesAsync(new VKAIRouteArgs(), [connA, connB], CancellationToken.None);
        var second = await router.ResolveCandidatesAsync(new VKAIRouteArgs(), [connA, connB], CancellationToken.None);

        // Assert
        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue();
        first.Value[0].Id.Should().NotBe(second.Value[0].Id);
    }
}
