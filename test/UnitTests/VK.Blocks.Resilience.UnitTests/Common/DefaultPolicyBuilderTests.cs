using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common;
using VK.Blocks.Resilience.Common.Internal;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Common;

public sealed class DefaultPolicyBuilderTests
{
    private static ServiceProvider CreateServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void Build_WithPolicies_ReturnsPipelineWithOrderedPolicies()
    {
        using var sp = CreateServiceProvider();
        var builder = new DefaultPolicyBuilder("test-pipeline", sp);

        var pipeline = builder
            .AddTimeout(TimeSpan.FromSeconds(5))
            .AddRetry(maxRetries: 2)
            .AddChaos(0.0)
            .Build();

        pipeline.Should().NotBeNull();
        pipeline.Policies.Should().HaveCount(3);
    }

    [Fact]
    public void AddPolicy_AddsCustomPolicy()
    {
        using var sp = CreateServiceProvider();
        var builder = new DefaultPolicyBuilder("custom", sp);
        var customPolicy = new Mock<IVKResiliencePolicy>();
        customPolicy.SetupGet(p => p.Metadata).Returns(new VKResilienceMetadata { StrategyName = "Custom", Order = 1 });

        var pipeline = builder.AddPolicy(customPolicy.Object).Build();

        pipeline.Policies.Should().ContainSingle().Which.Should().BeSameAs(customPolicy.Object);
    }

    [Fact]
    public void AddFallback_AddsFallbackPolicy()
    {
        using var sp = CreateServiceProvider();
        var builder = new DefaultPolicyBuilder("fb-pipeline", sp);

        var pipeline = builder
            .AddFallback<string>((_, _, _) => Task.FromResult(VKResult.Success("fallback")))
            .Build();

        pipeline.Policies.Should().ContainSingle();
        pipeline.Policies[0].Metadata.StrategyName.Should().Be("Fallback");
    }
}
