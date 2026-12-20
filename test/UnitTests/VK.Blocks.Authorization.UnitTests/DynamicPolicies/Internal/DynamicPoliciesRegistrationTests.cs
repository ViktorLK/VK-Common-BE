using System;
using System.Linq;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.Authorization.DynamicPolicies.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.DynamicPolicies.Internal;

public sealed class DynamicPoliciesRegistrationTests
{
    private readonly ServiceCollection _services = new();
    private readonly IConfiguration _configuration;

    public DynamicPoliciesRegistrationTests()
    {
        _services.AddLogging();
        _services.AddVKCoreBlock(new ConfigurationBuilder().Build());
        _services.AddVKBlockMarker<VKAuthorizationBlock>(); // Prerequisite for features

        var configBuilder = new ConfigurationBuilder();
        _configuration = configBuilder.Build();
    }

    [Fact]
    public void AddDynamicPolicies_ShouldRegisterCoreServices()
    {
        // Arrange
        var builderMock = new Mock<IVKAuthorizationBuilder>();
        builderMock.Setup(x => x.Services).Returns(_services);
        builderMock.Setup(x => x.Configuration).Returns(_configuration);

        // Act
        DynamicPoliciesFeature.Register(builderMock.Object);

        // Assert
        var provider = _services.BuildServiceProvider();

        provider.GetService<IVKDynamicPoliciesProvider>().Should().BeOfType<DefaultDynamicPoliciesProvider>();
        provider.GetService<IVKDynamicPoliciesEvaluator>().Should().BeOfType<DefaultDynamicPoliciesEvaluator>();
    }

    [Fact]
    public void AddDynamicPolicies_ShouldBeIdempotent()
    {
        // Arrange
        var builderMock = new Mock<IVKAuthorizationBuilder>();
        builderMock.Setup(x => x.Services).Returns(_services);
        builderMock.Setup(x => x.Configuration).Returns(_configuration);

        // Act
        DynamicPoliciesFeature.Register(builderMock.Object);
        var countBefore = _services.Count;

        DynamicPoliciesFeature.Register(builderMock.Object);

        // Assert
        _services.Count.Should().Be(countBefore);
    }

    [Theory]
    [InlineData(typeof(IVKDynamicPoliciesProvider), ServiceLifetime.Scoped)]
    [InlineData(typeof(IVKDynamicPoliciesEvaluator), ServiceLifetime.Scoped)]
    public void AddDynamicPolicies_ShouldRegisterWithExpectedLifetime(Type serviceType, ServiceLifetime expectedLifetime)
    {
        // Arrange
        var builderMock = new Mock<IVKAuthorizationBuilder>();
        builderMock.Setup(x => x.Services).Returns(_services);
        builderMock.Setup(x => x.Configuration).Returns(_configuration);

        // Act
        DynamicPoliciesFeature.Register(builderMock.Object);

        // Assert
        var descriptor = _services.FirstOrDefault(x => x.ServiceType == serviceType);
        descriptor.Should().NotBeNull();
        descriptor!.Lifetime.Should().Be(expectedLifetime);
    }
}

