using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Quota.Internal;
using Xunit;

namespace VK.Blocks.AI.Synapse.UnitTests.Quota;

/// <summary>
/// Simple custom TimeProvider for unit testing sliding time windows.
/// </summary>
internal sealed class ManualTestTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;

    public ManualTestTimeProvider(DateTimeOffset initialUtcNow)
    {
        _utcNow = initialUtcNow;
    }

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan duration)
    {
        _utcNow = _utcNow.Add(duration);
    }
}

/// <summary>
/// Unit tests for <see cref="DefaultAITokenBudgetManager"/>.
/// Follows AP.01, CS.01, CS.03, CS.06, and DL.01.
/// </summary>
public sealed class LocalAITokenBudgetManagerTests
{
    [Fact]
    public async Task ReserveTokensAsync_WhenBudgetDisabled_ReturnsSuccess()
    {
        // Arrange
        var options = new VKQuotaOptions { EnableTokenBudget = false };
        using var manager = new DefaultAITokenBudgetManager(options);
        var scope = new VKAIScopeKey("tenant-1");

        // Act
        var result = await manager.ReserveTokensAsync(scope, "inv-1", 1_000_000, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task ReserveTokensAsync_WhenWithinLimit_SucceedsAndRejectsWhenExceeded()
    {
        // Arrange
        var fakeTime = new ManualTestTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var options = new VKQuotaOptions
        {
            EnableTokenBudget = true,
            DefaultTokensPerMinute = 1000
        };
        using var manager = new DefaultAITokenBudgetManager(options, fakeTime);
        var scope = new VKAIScopeKey("tenant-1");

        // Act & Assert
        var r1 = await manager.ReserveTokensAsync(scope, "inv-1", 600, CancellationToken.None);
        r1.IsSuccess.Should().BeTrue();

        var r2 = await manager.ReserveTokensAsync(scope, "inv-2", 500, CancellationToken.None);
        r2.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task ReleaseReservationAsync_RefundsUnusedTokens()
    {
        // Arrange
        var fakeTime = new ManualTestTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var options = new VKQuotaOptions
        {
            EnableTokenBudget = true,
            DefaultTokensPerMinute = 1000
        };
        using var manager = new DefaultAITokenBudgetManager(options, fakeTime);
        var scope = new VKAIScopeKey("tenant-1");

        var r1 = await manager.ReserveTokensAsync(scope, "inv-1", 800, CancellationToken.None);
        r1.IsSuccess.Should().BeTrue();

        // Release refunds credit
        await manager.ReleaseTokensAsync(scope, "inv-1", CancellationToken.None);

        // Subsequent reservation within budget succeeds
        var r2 = await manager.ReserveTokensAsync(scope, "inv-2", 800, CancellationToken.None);
        r2.IsSuccess.Should().BeTrue();
    }
}
