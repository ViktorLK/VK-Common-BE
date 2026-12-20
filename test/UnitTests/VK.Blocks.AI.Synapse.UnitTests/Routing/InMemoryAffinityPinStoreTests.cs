using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI.Synapse.Routing.Internal;

namespace VK.Blocks.AI.Synapse.UnitTests.Routing;

public sealed class InMemoryAffinityPinStoreTests
{
    private sealed class MutableTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public MutableTimeProvider(DateTimeOffset start) => _utcNow = start;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    [Fact]
    public async Task PinIfUnsetAsync_And_GetPinnedConnectionAsync_ReturnsPinnedValueCaseInsensitively()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var store = new InMemoryAffinityPinStore(clock);

        await store.PinIfUnsetAsync("Session-1", "conn-a", TimeSpan.FromMinutes(10));
        await store.PinIfUnsetAsync("session-1", "conn-b", TimeSpan.FromMinutes(10));

        var pinned = await store.GetPinnedConnectionAsync("SESSION-1");
        pinned.Should().Be("conn-a");
    }

    [Fact]
    public async Task GetPinnedConnectionAsync_WhenExpired_ReturnsNullAndAllowsRepinning()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var store = new InMemoryAffinityPinStore(clock);

        await store.PinIfUnsetAsync("key-1", "conn-a", TimeSpan.FromSeconds(30));
        clock.Advance(TimeSpan.FromSeconds(31));

        (await store.GetPinnedConnectionAsync("key-1")).Should().BeNull();

        await store.PinIfUnsetAsync("key-1", "conn-b", TimeSpan.FromSeconds(30));
        (await store.GetPinnedConnectionAsync("key-1")).Should().Be("conn-b");
    }

    [Fact]
    public async Task PinIfUnsetAsync_WhenExistingExpired_ReplacesDirectly()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var store = new InMemoryAffinityPinStore(clock);

        await store.PinIfUnsetAsync("key-1", "conn-a", TimeSpan.FromSeconds(10));
        clock.Advance(TimeSpan.FromSeconds(15));

        await store.PinIfUnsetAsync("key-1", "conn-b", TimeSpan.FromSeconds(60));
        (await store.GetPinnedConnectionAsync("key-1")).Should().Be("conn-b");
    }

    [Fact]
    public async Task UnpinAsync_OnlyRemovesWhenExpectedConnectionIdMatches()
    {
        var store = new InMemoryAffinityPinStore();
        await store.PinIfUnsetAsync("key-1", "conn-a");

        await store.UnpinAsync("key-1", "conn-other");
        (await store.GetPinnedConnectionAsync("key-1")).Should().Be("conn-a");

        await store.UnpinAsync("key-1", "CONN-A");
        (await store.GetPinnedConnectionAsync("key-1")).Should().BeNull();
    }

    [Fact]
    public async Task BlankInputs_AreIgnoredGracefully()
    {
        var store = new InMemoryAffinityPinStore();

        (await store.GetPinnedConnectionAsync("   ")).Should().BeNull();
        await store.PinIfUnsetAsync("", "conn-a");
        await store.PinIfUnsetAsync("key-1", "  ");
        await store.UnpinAsync("", "conn-a");
        await store.UnpinAsync("key-1", "");

        (await store.GetPinnedConnectionAsync("key-1")).Should().BeNull();
    }

    [Fact]
    public async Task CancelledToken_ThrowsOperationCanceledException()
    {
        var store = new InMemoryAffinityPinStore();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await FluentActions.Invoking(() => store.GetPinnedConnectionAsync("k", cts.Token).AsTask())
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Invoking(() => store.PinIfUnsetAsync("k", "c", cancellationToken: cts.Token).AsTask())
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Invoking(() => store.UnpinAsync("k", "c", cts.Token).AsTask())
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task PinIfUnsetAsync_WhenExceedingMaxCapacity_EvictsExpiredOrOldest()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var store = new InMemoryAffinityPinStore(clock);

        // First entry expires earliest
        await store.PinIfUnsetAsync("earliest", "conn-0", TimeSpan.FromMinutes(1));
        for (int i = 1; i < 4096; i++)
        {
            await store.PinIfUnsetAsync($"k-{i}", $"conn-{i}", TimeSpan.FromMinutes(10));
        }

        // Adding 4097th key triggers eviction of the earliest-expiring entry
        await store.PinIfUnsetAsync("overflow", "conn-overflow", TimeSpan.FromMinutes(10));

        (await store.GetPinnedConnectionAsync("earliest")).Should().BeNull();
        (await store.GetPinnedConnectionAsync("overflow")).Should().Be("conn-overflow");

        // Now advance past expiry of all remaining entries and insert another to hit expired-eviction branch
        clock.Advance(TimeSpan.FromMinutes(15));
        await store.PinIfUnsetAsync("post-expiry", "conn-new", TimeSpan.FromMinutes(10));
        (await store.GetPinnedConnectionAsync("post-expiry")).Should().Be("conn-new");
    }
}
