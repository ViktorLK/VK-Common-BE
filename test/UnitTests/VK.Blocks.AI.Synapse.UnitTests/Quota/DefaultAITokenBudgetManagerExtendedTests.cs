using System;
using System.Threading.Tasks;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Quota.Internal;

namespace VK.Blocks.AI.Synapse.UnitTests.Quota;

public sealed class DefaultAITokenBudgetManagerExtendedTests
{
    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _utcNow = start;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    [Fact]
    public async Task ReserveAndSettle_HandlesUnderBudgetCreditRefundExactAndOverBudgetDebt()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using var mgr = new DefaultAITokenBudgetManager(new VKQuotaOptions { DefaultTokensPerMinute = 1000 }, clock);
        var scope = new VKAIScopeKey("t-budget");

        // Duplicate invocationId is idempotent
        (await mgr.ReserveTokensAsync(scope, "inv-1", 600)).IsSuccess.Should().BeTrue();
        (await mgr.ReserveTokensAsync(scope, "inv-1", 600)).IsSuccess.Should().BeTrue();

        // Settle with fewer tokens (200) -> 400 credit refunded
        (await mgr.SettleTokensAsync(scope, "inv-1", 200)).IsSuccess.Should().BeTrue();

        // Reserve 400 -> drawn completely from refund credit
        (await mgr.ReserveTokensAsync(scope, "inv-2", 400)).IsSuccess.Should().BeTrue();
        // Settle exact (400)
        (await mgr.SettleTokensAsync(scope, "inv-2", 400)).IsSuccess.Should().BeTrue();

        // Reserve 300, then settle with 1200 -> over-budget incurs debt
        (await mgr.ReserveTokensAsync(scope, "inv-3", 300)).IsSuccess.Should().BeTrue();
        (await mgr.SettleTokensAsync(scope, "inv-3", 1200)).IsSuccess.Should().BeTrue();

        // Next reservation exceeding TPM with debt -> fails QuotaExceeded
        var blocked = await mgr.ReserveTokensAsync(scope, "inv-4", 800);
        blocked.IsFailure.Should().BeTrue();
        blocked.FirstError.Code.Should().Be(VKAISynapseErrors.QuotaExceeded.Code);
    }

    [Fact]
    public async Task ReserveTokensAsync_WhenDisabledOrNonPositive_SucceedsImmediately()
    {
        using var mgr = new DefaultAITokenBudgetManager(new VKQuotaOptions { EnableTokenBudget = false });
        var scope = new VKAIScopeKey("t-off");

        (await mgr.ReserveTokensAsync(scope, "inv-1", 5000)).IsSuccess.Should().BeTrue();
        (await mgr.SettleTokensAsync(scope, "inv-1", 5000)).IsSuccess.Should().BeTrue();
        (await mgr.ReleaseTokensAsync(scope, "inv-1")).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task StaleReservations_ArePrunedAfterTtl()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using var mgr = new DefaultAITokenBudgetManager(new VKQuotaOptions { DefaultTokensPerMinute = 1000 }, clock);
        var scope = new VKAIScopeKey("t-stale");

        (await mgr.ReserveTokensAsync(scope, "inv-old", 700)).IsSuccess.Should().BeTrue();

        // Advance past 10-minute StaleReservationTtl -> stale entry is pruned, so re-using "inv-old" is no longer treated as an idempotent duplicate
        clock.Advance(TimeSpan.FromMinutes(11));

        var reattempt = await mgr.ReserveTokensAsync(scope, "inv-old", 700);
        reattempt.IsFailure.Should().BeTrue();
        reattempt.FirstError.Code.Should().Be(VKAISynapseErrors.QuotaExceeded.Code);
    }

    [Fact]
    public async Task Dispose_ThrowsObjectDisposedExceptionOnSubsequentCalls()
    {
        var mgr = new DefaultAITokenBudgetManager(new VKQuotaOptions());
        var scope = new VKAIScopeKey("t-disp");

        mgr.Dispose();
        mgr.Dispose();

        await FluentActions.Invoking(() => mgr.ReserveTokensAsync(scope, "inv-1", 10))
            .Should().ThrowAsync<ObjectDisposedException>();
        await FluentActions.Invoking(() => mgr.SettleTokensAsync(scope, "inv-1", 10))
            .Should().ThrowAsync<ObjectDisposedException>();
        await FluentActions.Invoking(() => mgr.ReleaseTokensAsync(scope, "inv-1"))
            .Should().ThrowAsync<ObjectDisposedException>();
    }
}
