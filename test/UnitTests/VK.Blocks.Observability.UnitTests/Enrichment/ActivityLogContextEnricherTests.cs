using System.Collections.Generic;
using System.Diagnostics;
using FluentAssertions;
using Moq;
using VK.Blocks.Observability;
using Xunit;

namespace VK.Blocks.Observability.UnitTests.Enrichment;

public sealed class VKActivityLogContextEnricherTests
{
    [Fact]
    public void Enrich_WhenActivityIsNull_ShouldReturnNullScope()
    {
        // Arrange
        Activity.Current = null;
        var enricher = new VKActivityLogContextEnricher(new List<IVKLogEnricher>());

        // Act
        using var scope = enricher.Enrich();

        // Assert
        scope.Should().NotBeNull();
    }

    [Fact]
    public void Enrich_WhenActivityExists_ShouldEnrichFromLogEnrichers()
    {
        // Arrange
        using var activity = new Activity("TestActivity").Start();
        var logEnricherMock = new Mock<IVKLogEnricher>();
        logEnricherMock.Setup(e => e.Enrich(It.IsAny<Action<string, object?>>()))
            .Callback<Action<string, object?>>(adder => adder("test.key", "test.value"));

        var enricher = new VKActivityLogContextEnricher(new[] { logEnricherMock.Object });

        // Act
        using var scope = enricher.Enrich();

        // Assert
        // The scope itself is internal/private so we can't easily inspect properties
        // but we can verify the enricher was called.
        logEnricherMock.Verify(e => e.Enrich(It.IsAny<Action<string, object?>>()), Times.Once);
    }
}
