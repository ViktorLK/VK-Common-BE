using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.Resilience.Common.Internal;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Common;

/// <summary>
/// Unit tests for <see cref="DefaultPolicyRegistry"/>.
/// Follows AP.01, CS.01, and DL.01.
/// </summary>
public sealed class DefaultPolicyRegistryTests
{
    private readonly IServiceProvider _serviceProvider;
    private readonly DefaultPolicyRegistry _registry;

    public DefaultPolicyRegistryTests()
    {
        var services = new ServiceCollection();
        _serviceProvider = services.BuildServiceProvider();
        _registry = new DefaultPolicyRegistry(_serviceProvider);
    }

    [Fact]
    public void RegisterPipeline_And_GetPipeline_ReturnsRegisteredInstance()
    {
        // Arrange
        var mockPipeline = new Mock<IVKResiliencePipeline>();
        mockPipeline.Setup(p => p.PipelineName).Returns("pipe-1");

        // Act
        _registry.RegisterPipeline("pipe-1", mockPipeline.Object);
        var pipeline = _registry.GetPipeline("pipe-1");

        // Assert
        pipeline.Should().BeSameAs(mockPipeline.Object);
        _registry.RegisteredPipelineNames.Should().Contain("pipe-1");
    }

    [Fact]
    public void TryGetPipeline_WhenNotExists_ReturnsFalse()
    {
        // Act
        var found = _registry.TryGetPipeline("non-existent", out var pipeline);

        // Assert
        found.Should().BeFalse();
        pipeline.Should().BeNull();
    }

    [Fact]
    public void GetPipeline_WhenNotExists_ThrowsKeyNotFoundException()
    {
        // Act
        var act = () => _registry.GetPipeline("missing-pipeline");

        // Assert
        act.Should().Throw<KeyNotFoundException>();
    }
}
