using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Cost.Internal;

namespace VK.Blocks.AI.Synapse.UnitTests.Cost;

public sealed class InMemoryAICostLedgerTests
{
    private readonly InMemoryAICostLedger _sut = new();

    [Fact]
    public async Task RecordAsync_DeduplicatesByInvocationIdAndAttemptNo()
    {
        var scope = new VKAIScopeKey("t1");
        var entry1 = CreateEntry("inv-1", 1, scope, 0.25m, isPriced: true);
        var entry1Dup = CreateEntry("inv-1", 1, scope, 0.99m, isPriced: true);
        var entry2 = CreateEntry("inv-1", 2, scope, 0.50m, isPriced: true);

        (await _sut.RecordAsync(entry1)).Should().BeTrue();
        (await _sut.RecordAsync(entry1Dup)).Should().BeFalse();
        (await _sut.RecordAsync(entry2)).Should().BeTrue();

        var total = await _sut.GetTotalCostAsync(scope);
        total.Should().Be(0.75m);
    }

    [Fact]
    public async Task GetTotalCostAsync_And_GetEntriesAsync_FilterByScopeTagsAndPricedStatus()
    {
        var scopeA = new VKAIScopeKey("tA");
        var scopeB = new VKAIScopeKey("tB");

        await _sut.RecordAsync(CreateEntry("inv-1", 1, scopeA, 1.00m, isPriced: true, runId: "run-1", sessionId: "sess-1"));
        await _sut.RecordAsync(CreateEntry("inv-2", 1, scopeA, 2.00m, isPriced: false, runId: "run-1", sessionId: "sess-1"));
        await _sut.RecordAsync(CreateEntry("inv-3", 1, scopeA, 3.00m, isPriced: true, runId: "run-2", sessionId: "sess-1"));
        await _sut.RecordAsync(CreateEntry("inv-4", 1, scopeB, 5.00m, isPriced: true, runId: "run-1", sessionId: "sess-1"));

        (await _sut.GetTotalCostAsync(scopeA)).Should().Be(4.00m);
        (await _sut.GetEntriesAsync(scopeA)).Should().HaveCount(3);

        var runFilter = new VKAICorrelationTags { RunId = "run-1" };
        (await _sut.GetTotalCostAsync(scopeA, runFilter)).Should().Be(1.00m);
        (await _sut.GetEntriesAsync(scopeA, runFilter)).Should().HaveCount(2);

        var sessionMismatch = new VKAICorrelationTags { SessionId = "sess-other" };
        (await _sut.GetTotalCostAsync(scopeA, sessionMismatch)).Should().Be(0m);
        (await _sut.GetEntriesAsync(scopeA, sessionMismatch)).Should().BeEmpty();
    }

    [Fact]
    public async Task CancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var scope = new VKAIScopeKey("t1");

        await FluentActions.Invoking(() => _sut.RecordAsync(CreateEntry("inv-1", 1, scope, 1m, true), cts.Token).AsTask())
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Invoking(() => _sut.GetTotalCostAsync(scope, cancellationToken: cts.Token).AsTask())
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Invoking(() => _sut.GetEntriesAsync(scope, cancellationToken: cts.Token).AsTask())
            .Should().ThrowAsync<OperationCanceledException>();
    }

    private static VKAICostLedgerEntry CreateEntry(
        string invocationId,
        int attemptNo,
        VKAIScopeKey scope,
        decimal amount,
        bool isPriced,
        string? runId = null,
        string? sessionId = null)
    {
        return new VKAICostLedgerEntry
        {
            InvocationId = invocationId,
            AttemptNo = attemptNo,
            ScopeKey = scope,
            Provider = "OpenAI",
            ModelId = "gpt-4o",
            Cost = isPriced ? VKAICostResult.Priced(amount) : VKAICostResult.Unpriced,
            Tags = new VKAICorrelationTags { RunId = runId, SessionId = sessionId },
            Usage = new VKAIUsageMetrics
            {
                PromptTokens = 100,
                CompletionTokens = 50,
                CachedTokens = 10,
                ReasoningTokens = 5,
                Duration = TimeSpan.FromMilliseconds(200),
                EstimatedCost = amount
            },
            RecordedAt = DateTimeOffset.UtcNow
        };
    }
}
