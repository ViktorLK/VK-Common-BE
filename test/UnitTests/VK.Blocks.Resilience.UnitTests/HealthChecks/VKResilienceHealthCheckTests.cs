using FluentAssertions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Moq;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.HealthChecks;

/// <summary>
/// Unit tests for <see cref="VKResilienceHealthCheck"/>.
/// Follows AP.01, CS.01, CS.03, and DL.01.
/// </summary>
public sealed class VKResilienceHealthCheckTests
{
    private readonly Mock<IVKCircuitBreaker> _circuitBreakerMock = new();
    private readonly VKResilienceHealthCheck _healthCheck;

    public VKResilienceHealthCheckTests()
    {
        _healthCheck = new VKResilienceHealthCheck(_circuitBreakerMock.Object);
    }

    [Fact]
    public async Task CheckHealthAsync_WhenNoOpenCircuits_ReturnsHealthy()
    {
        // Arrange
        _circuitBreakerMock.Setup(c => c.GetKeysOnCooldown()).Returns(new List<string>());

        // Act
        var result = await _healthCheck.CheckHealthAsync(new HealthCheckContext());

        // Assert
        result.Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task CheckHealthAsync_WhenOpenCircuitsExist_ReturnsDegradedWithOpenKeys()
    {
        // Arrange
        _circuitBreakerMock.Setup(c => c.GetKeysOnCooldown()).Returns(new List<string> { "payment-gateway", "ai-service" });

        // Act
        var result = await _healthCheck.CheckHealthAsync(new HealthCheckContext());

        // Assert
        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Contain("payment-gateway");
        result.Description.Should().Contain("ai-service");
        result.Data.Should().ContainKey("OpenCircuitBreakers");
    }
}
