using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.DependencyInjection;

/// <summary>
/// Unit tests for <see cref="VKResilienceBlock"/> DI registration and builder extensions.
/// Follows AP.01, AP.02, BB.03, and DL.01.
/// </summary>
public sealed class ResilienceRegistrationTests
{
    [Fact]
    public void AddVKResilienceBlock_RegistersCoreServicesAndDefaultOptions()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVKCoreBlock(new ConfigurationBuilder().Build());

        // Act
        services.AddVKResilienceBlock(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetService<IVKResilienceExecutor>().Should().NotBeNull();
        provider.GetService<IVKPolicyRegistry>().Should().NotBeNull();
        provider.GetService<IVKRetryBudget>().Should().NotBeNull();
        provider.GetService<IVKCircuitBreaker>().Should().NotBeNull();
        provider.GetService<VKResilienceHealthCheck>().Should().NotBeNull();

        provider.GetService<VKRetryOptions>().Should().NotBeNull();
        provider.GetService<VKTimeoutOptions>().Should().NotBeNull();
        provider.GetService<VKCircuitBreakerOptions>().Should().NotBeNull();
    }

    [Fact]
    public void AddVKResilienceBlock_WhenCalledMultipleTimes_IsIdempotent()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVKCoreBlock(new ConfigurationBuilder().Build());

        // Act
        var config = new ConfigurationBuilder().Build();
        services.AddVKResilienceBlock(config);
        services.AddVKResilienceBlock(config);
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetServices<IVKResilienceExecutor>().Should().HaveCount(1);
        provider.GetServices<IVKPolicyRegistry>().Should().HaveCount(1);
    }

    [Fact]
    public void AddVKResilienceBlock_SeedsStandardPipelinesInRegistry()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVKCoreBlock(new ConfigurationBuilder().Build());
        services.AddVKResilienceBlock(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        // Act
        var registry = provider.GetRequiredService<IVKPolicyRegistry>();

        // Assert
        registry.TryGetPipeline(VKResiliencePipelines.Default, out var defaultPipeline).Should().BeTrue();
        defaultPipeline.Should().NotBeNull();

        registry.TryGetPipeline(VKResiliencePipelines.Http, out var httpPipeline).Should().BeTrue();
        httpPipeline.Should().NotBeNull();
    }
}
