using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using VK.Blocks.AI.Synapse.Quota.Internal;
using VK.Blocks.AI.Synapse.UnitTests.Builders;
using VK.Blocks.Resilience;
using Xunit;

namespace VK.Blocks.AI.Synapse.UnitTests.Quota;

/// <summary>
/// Unit tests for <see cref="DefaultAIProviderTracker"/>.
/// Follows AP.01, CS.01, and DL.01.
/// </summary>
public sealed class DefaultAIProviderTrackerTests
{
    private readonly Mock<IVKCircuitBreaker> _circuitBreakerMock = new();
    private readonly Mock<IVKAIRateLimiter> _rateLimiterMock = new();
    private readonly Mock<IVKAIMetricsCollector> _metricsCollectorMock = new();
    private readonly DefaultAIProviderTracker _tracker;

    public DefaultAIProviderTrackerTests()
    {
        _tracker = new DefaultAIProviderTracker(
            _circuitBreakerMock.Object,
            _rateLimiterMock.Object,
            _metricsCollectorMock.Object);
    }

    [Fact]
    public void IsAvailable_WhenConnectionIsNull_ReturnsFalse()
    {
        // Act & Assert
        _tracker.IsAvailable(null!).Should().BeFalse();
    }

    [Fact]
    public void IsAvailable_WhenCircuitOpenOrRateLimited_ReturnsFalse()
    {
        // Arrange
        var conn = new VKAIConnectionBuilder().Build();

        _circuitBreakerMock
            .Setup(c => c.GetSnapshot(conn.Id))
            .Returns(new VKCircuitHealthSnapshot { Key = conn.Id, State = VKCircuitState.Closed });
        _rateLimiterMock.Setup(r => r.HasAvailableCapacity(conn)).Returns(false);

        // Act & Assert
        _tracker.IsAvailable(conn).Should().BeFalse();

        _circuitBreakerMock
            .Setup(c => c.GetSnapshot(conn.Id))
            .Returns(new VKCircuitHealthSnapshot { Key = conn.Id, State = VKCircuitState.Open });
        _rateLimiterMock.Setup(r => r.HasAvailableCapacity(conn)).Returns(true);

        // Act & Assert
        _tracker.IsAvailable(conn).Should().BeFalse();
    }

    [Fact]
    public void IsAvailable_WhenBothCircuitAndRateLimiterAllow_ReturnsTrue()
    {
        // Arrange
        var conn = new VKAIConnectionBuilder().Build();
        _circuitBreakerMock
            .Setup(c => c.GetSnapshot(conn.Id))
            .Returns(new VKCircuitHealthSnapshot { Key = conn.Id, State = VKCircuitState.Closed });
        _rateLimiterMock.Setup(r => r.HasAvailableCapacity(conn)).Returns(true);

        // Act & Assert
        _tracker.IsAvailable(conn).Should().BeTrue();
    }

    [Fact]
    public void RecordMetrics_PassesMetricsToCollector()
    {
        // Arrange
        var conn = new VKAIConnectionBuilder().Build();
        var latency = TimeSpan.FromMilliseconds(200);

        // Act
        _tracker.RecordMetrics(conn, 1500, latency);
        _tracker.RecordMetrics(null!, 1500, latency);

        // Assert
        _metricsCollectorMock.Verify(m => m.RecordMetrics(conn, 1500, latency), Times.Once);
    }

    [Fact]
    public void GetProvidersOnCooldown_ReturnsCooldownListFromCircuitBreaker()
    {
        // Arrange
        var conn = new VKAIConnectionBuilder().Build();
        _circuitBreakerMock
            .Setup(c => c.GetSnapshot(conn.Id))
            .Returns(new VKCircuitHealthSnapshot { Key = conn.Id, State = VKCircuitState.Open });
        _circuitBreakerMock
            .Setup(c => c.GetKeysOnCooldown())
            .Returns(new List<string> { conn.Id });

        // Track connection first via RecordMetrics
        _tracker.RecordMetrics(conn, 10, TimeSpan.FromMilliseconds(50));

        // Act
        var result = _tracker.GetProvidersOnCooldown();

        // Assert
        result.Should().ContainSingle().Which.Id.Should().Be(conn.Id);
    }
}
