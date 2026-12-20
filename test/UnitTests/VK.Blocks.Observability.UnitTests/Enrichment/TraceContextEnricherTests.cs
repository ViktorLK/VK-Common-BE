using System.Collections.Generic;
using System.Diagnostics;
using FluentAssertions;
using VK.Blocks.Observability;
using Xunit;

namespace VK.Blocks.Observability.UnitTests.Enrichment;

public sealed class VKTraceContextEnricherTests
{
    [Fact]
    public void Enrich_WhenActivityExists_ShouldAddTraceProperties()
    {
        // Arrange
        using var activity = new Activity("TestActivity").Start();
        var enricher = new VKTraceContextEnricher();
        var properties = new Dictionary<string, object?>();

        // Act
        enricher.Enrich((k, v) => properties[k] = v);

        // Assert
        properties["trace.id"].Should().Be(activity.TraceId.ToHexString());
        properties["span.id"].Should().Be(activity.SpanId.ToHexString());
    }

    [Fact]
    public void Enrich_WhenNoActivity_ShouldDoNothing()
    {
        // Arrange
        Activity.Current = null;
        var enricher = new VKTraceContextEnricher();
        var properties = new Dictionary<string, object?>();

        // Act
        enricher.Enrich((k, v) => properties[k] = v);

        // Assert
        properties.Should().BeEmpty();
    }
}





