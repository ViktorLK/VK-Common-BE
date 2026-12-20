using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Quota.Internal;
using VK.Blocks.AI.Synapse.UnitTests.Builders;
using Xunit;

namespace VK.Blocks.AI.Synapse.UnitTests.Quota;

/// <summary>
/// Unit tests for <see cref="DefaultAIRateLimiter"/>.
/// Follows AP.01, CS.01, and DL.01.
/// </summary>
public sealed class LocalAIRateLimiterTests : IDisposable
{
    private readonly VKQuotaOptions _options;
    private readonly DefaultAIRateLimiter _aiRateLimiter;

    public LocalAIRateLimiterTests()
    {
        _options = new VKQuotaOptions
        {
            DefaultMaxConcurrency = 2,
            DefaultRequestsPerMinute = 120
        };
        _aiRateLimiter = new DefaultAIRateLimiter(_options);
    }

    public void Dispose() => _aiRateLimiter.Dispose();

    [Fact]
    public void HasAvailableCapacity_WhenConnectionNull_ReturnsFalse()
    {
        // Act & Assert
        _aiRateLimiter.HasAvailableCapacity(null!).Should().BeFalse();
    }

    [Fact]
    public void HasAvailableCapacity_WhenUnusedConnection_ReturnsTrue()
    {
        // Arrange
        var conn = new VKAIConnectionBuilder().WithMaxConcurrency(2).Build();

        // Act & Assert
        _aiRateLimiter.HasAvailableCapacity(conn).Should().BeTrue();
    }

    [Fact]
    public async Task AcquireLeaseAsync_WhenConcurrencyReached_RejectsUntilReleased()
    {
        // Arrange
        var conn = new VKAIConnectionBuilder().WithMaxConcurrency(1).Build();

        // Act
        using var firstLease = await _aiRateLimiter.AcquireLeaseAsync(conn, "res-1", CancellationToken.None);
        firstLease.IsAcquired.Should().BeTrue();
        _aiRateLimiter.HasAvailableCapacity(conn).Should().BeFalse();

        using var secondLease = await _aiRateLimiter.AcquireLeaseAsync(conn, "res-2", CancellationToken.None);
        secondLease.IsAcquired.Should().BeFalse();

        // Release first lease
        firstLease.Dispose();
        _aiRateLimiter.HasAvailableCapacity(conn).Should().BeTrue();

        using var thirdLease = await _aiRateLimiter.AcquireLeaseAsync(conn, "res-3", CancellationToken.None);
        thirdLease.IsAcquired.Should().BeTrue();
    }
}
