using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Observability;
using Xunit;

namespace VK.Blocks.Observability.UnitTests.Enrichment;

public sealed class VKUserContextEnricherTests
{
    private readonly Mock<IVKUserCoordinate> _userContextMock;
    private readonly VKObservabilityOptions _options;

    public VKUserContextEnricherTests()
    {
        _userContextMock = new Mock<IVKUserCoordinate>();
        _options = new VKObservabilityOptions
        {
            ApplicationName = "TestApp",
            IncludeUserName = true
        };
    }

    [Fact]
    public void Enrich_WhenUserIsAuthenticated_ShouldAddProperties()
    {
        // Arrange
        var userId = new VKUserId(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        _userContextMock.Setup(c => c.UserId).Returns(userId);

        var enricher = new VKUserContextEnricher(_userContextMock.Object, _options);
        var properties = new Dictionary<string, object?>();

        // Act
        enricher.Enrich((k, v) => properties[k] = v);

        // Assert
        properties["user.id"].Should().Be(userId.ToString());
    }

    [Fact]
    public void Enrich_WhenUserNotAuthenticated_ShouldNotAddProperties()
    {
        // Arrange
        _userContextMock.Setup(c => c.UserId).Returns(VKUserId.Anonymous);

        var enricher = new VKUserContextEnricher(_userContextMock.Object, _options);
        var properties = new Dictionary<string, object?>();

        // Act
        enricher.Enrich((k, v) => properties[k] = v);

        // Assert
        properties.Should().NotContainKey("user.id");
    }
}
