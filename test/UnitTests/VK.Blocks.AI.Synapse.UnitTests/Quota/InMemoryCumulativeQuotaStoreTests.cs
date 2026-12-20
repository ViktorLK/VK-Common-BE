using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse.Quota.Internal;

namespace VK.Blocks.AI.Synapse.UnitTests.Quota;

public sealed class InMemoryCumulativeQuotaStoreTests
{
    private readonly InMemoryCumulativeQuotaStore _sut = new();

    [Fact]
    public async Task GetUsageAsync_WhenUnrecorded_ReturnsZeroUsage()
    {
        var usage = await _sut.GetUsageAsync(new VKAIScopeKey("missing"));

        usage.TotalTokens.Should().Be(0);
        usage.TotalCost.Should().Be(0m);
    }

    [Fact]
    public async Task RecordUsageAsync_AccumulatesPositiveValuesPerScopeAndIgnoresNonPositive()
    {
        var scopeA = new VKAIScopeKey("tenant-a");
        var scopeB = new VKAIScopeKey("tenant-b");

        await _sut.RecordUsageAsync(scopeA, 0, 0m);
        await _sut.RecordUsageAsync(scopeA, -10, -1m);
        await _sut.RecordUsageAsync(scopeA, 150, 0.12m);
        await _sut.RecordUsageAsync(scopeA, 50, 0.08m);
        await _sut.RecordUsageAsync(scopeB, 500, 1.50m);

        var usageA = await _sut.GetUsageAsync(scopeA);
        usageA.TotalTokens.Should().Be(200);
        usageA.TotalCost.Should().Be(0.20m);

        var usageB = await _sut.GetUsageAsync(scopeB);
        usageB.TotalTokens.Should().Be(500);
        usageB.TotalCost.Should().Be(1.50m);
    }

    [Fact]
    public async Task CancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var scope = new VKAIScopeKey("t1");

        await FluentActions.Invoking(() => _sut.GetUsageAsync(scope, cts.Token).AsTask())
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Invoking(() => _sut.RecordUsageAsync(scope, 10, 1m, cts.Token).AsTask())
            .Should().ThrowAsync<OperationCanceledException>();
    }
}
