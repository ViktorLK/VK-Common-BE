using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.Options;
using VK.Blocks.Observability;
using Xunit;

namespace VK.Blocks.Observability.UnitTests.Enrichment;

public sealed class VKApplicationEnricherTests
{
    [Fact]
    public void Enrich_ShouldAddApplicationProperties()
    {
        // Arrange
        var options = new VKObservabilityOptions
        {
            ApplicationName = "TestApp",
            ServiceVersion = "2.0.0",
            Environment = "Staging"
        };
        var enricher = new VKApplicationEnricher(options);
        var properties = new Dictionary<string, object?>();

        // Act
        enricher.Enrich((k, v) => properties[k] = v);

        // Assert
        properties["service.name"].Should().Be("TestApp");
        properties["service.version"].Should().Be("2.0.0");
        properties["deployment.environment"].Should().Be("Staging");
    }
}
