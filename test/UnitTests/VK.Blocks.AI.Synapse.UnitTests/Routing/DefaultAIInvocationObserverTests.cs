using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Resilience.Internal;
using VK.Blocks.AI.Synapse.Routing.Internal;
using VK.Blocks.AI.Synapse.UnitTests.Builders;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.Synapse.UnitTests.Routing;

public sealed class DefaultAIInvocationObserverTests
{
    private readonly Mock<IVKAIProviderPool> _poolMock = new();
    private readonly Mock<IVKAIProviderTracker> _trackerMock = new();
    private readonly Mock<IVKCircuitBreaker> _cbMock = new();
    private readonly Mock<IVKAICostCalculator> _costCalcMock = new();
    private readonly Mock<IVKAICostLedger> _ledgerMock = new();
    private readonly Mock<IVKAITokenBudgetManager> _tokenBudgetMock = new();
    private readonly Mock<IVKAICumulativeQuotaStore> _quotaStoreMock = new();
    private readonly Mock<IVKAIAffinityPinStore> _pinStoreMock = new();
    private readonly IVKAIFailurePolicy _failurePolicy = new DefaultAIFailurePolicy();
    private readonly InFlightAttemptRegistry _registry = new();

    public DefaultAIInvocationObserverTests()
    {
        var conn = new VKAIConnectionBuilder().WithId("conn-1").WithProvider(VKAIProviderType.OpenAI).WithModelId("gpt-4o").Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([conn]));
        _costCalcMock.Setup(c => c.CalculateCost(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>()))
            .Returns(VKAICostResult.Priced(0.05m));
        _ledgerMock.Setup(l => l.RecordAsync(It.IsAny<VKAICostLedgerEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _quotaStoreMock.Setup(q => q.RecordUsageAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<long>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);
        _tokenBudgetMock.Setup(t => t.SettleTokensAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success());
        _tokenBudgetMock.Setup(t => t.ReleaseTokensAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success());
    }

    private DefaultAIInvocationObserver CreateSut(VKAIResilienceOptions? resilienceOptions = null) =>
        new(
            _poolMock.Object,
            _trackerMock.Object,
            _cbMock.Object,
            _costCalcMock.Object,
            _ledgerMock.Object,
            _tokenBudgetMock.Object,
            _quotaStoreMock.Object,
            _pinStoreMock.Object,
            _failurePolicy,
            resilienceOptions ?? new VKAIResilienceOptions(),
            _registry,
            TimeProvider.System,
            NullLogger<DefaultAIInvocationObserver>.Instance);

    [Fact]
    public void IsNoOp_ReturnsFalse()
    {
        CreateSut().IsNoOp.Should().BeFalse();
    }

    [Fact]
    public async Task ReportAsync_OnSuccess_UpdatesHealthPinsTrackerCostLedgerQuotaAndSettlesTokens()
    {
        bool observed = false;
        _registry.Register("res-1", () => observed = true);

        var scope = new VKAIScopeKey("t1");
        var outcome = new VKAIInvocationOutcome
        {
            InvocationId = "inv-1",
            ReservationId = "res-1",
            AttemptNo = 1,
            ConnectionId = "conn-1",
            IsSuccess = true,
            ScopeKey = scope,
            AffinityKey = "aff-1",
            InputTokens = 100,
            OutputTokens = 50,
            CachedTokens = 10,
            ReasoningTokens = 5,
            Duration = TimeSpan.FromMilliseconds(350),
            TimeToFirstToken = TimeSpan.FromMilliseconds(120),
            CorrelationTags = new VKAICorrelationTags { TraceId = "tr-1" }
        };

        var sut = CreateSut();
        await sut.ReportAsync(outcome);

        observed.Should().BeTrue();
        _cbMock.Verify(cb => cb.RecordOutcome("conn-1", true, TimeSpan.FromMilliseconds(120), It.IsAny<string?>(), It.IsAny<TimeSpan?>(), 3, It.IsAny<double?>(), 20, TimeSpan.FromSeconds(15)), Times.Once);
        _pinStoreMock.Verify(p => p.PinIfUnsetAsync("aff-1", "conn-1", null, It.IsAny<CancellationToken>()), Times.Once);
        _trackerMock.Verify(t => t.RecordMetrics(It.Is<VKAIConnection>(c => c.Id == "conn-1"), 150, TimeSpan.FromMilliseconds(350)), Times.Once);
        _ledgerMock.Verify(l => l.RecordAsync(It.Is<VKAICostLedgerEntry>(e => e.InvocationId == "inv-1" && e.Cost.Amount == 0.05m), It.IsAny<CancellationToken>()), Times.Once);
        _quotaStoreMock.Verify(q => q.RecordUsageAsync(scope, 150, 0.05m, It.IsAny<CancellationToken>()), Times.Once);
        _tokenBudgetMock.Verify(t => t.SettleTokensAsync(scope, "res-1", 150, It.IsAny<CancellationToken>()), Times.Once);

        // Duplicate attempt is ignored
        await sut.ReportAsync(outcome);
        _ledgerMock.Verify(l => l.RecordAsync(It.IsAny<VKAICostLedgerEntry>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReportAsync_OnRateLimitFailureWithZeroTokens_RecordsCooldownUnpinsAndReleasesTokens()
    {
        var scope = new VKAIScopeKey("t1");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var outcome = new VKAIInvocationOutcome
        {
            InvocationId = "inv-rl",
            AttemptNo = 1,
            ConnectionId = "conn-1",
            IsSuccess = false,
            FailureKind = VKAIFailureKind.RateLimited,
            HttpStatusCode = 429,
            RetryAfter = TimeSpan.FromSeconds(12),
            ScopeKey = scope,
            CorrelationTags = new VKAICorrelationTags { SessionId = "sess-1" }
        };

        await CreateSut().ReportAsync(outcome, cts.Token);

        _cbMock.Verify(cb => cb.RecordCooldown("conn-1", TimeSpan.FromSeconds(12), "HTTP 429 RateLimited"), Times.Once);
        _pinStoreMock.Verify(p => p.UnpinAsync("sess-1", "conn-1", CancellationToken.None), Times.Once);
        _tokenBudgetMock.Verify(t => t.ReleaseTokensAsync(scope, "inv-rl", CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task ReportAsync_OnAuthFailureWithPartialTokens_IsolatesAndSettlesTokens()
    {
        var scope = new VKAIScopeKey("t1");
        var outcome = new VKAIInvocationOutcome
        {
            InvocationId = "inv-auth",
            AttemptNo = 1,
            ConnectionId = "conn-1",
            IsSuccess = false,
            FailureKind = VKAIFailureKind.AuthFailed,
            HttpStatusCode = 401,
            ScopeKey = scope,
            InputTokens = 40,
            OutputTokens = 10
        };

        await CreateSut().ReportAsync(outcome);

        _cbMock.Verify(cb => cb.Isolate("conn-1", "HTTP 401 AuthFailed"), Times.Once);
        _ledgerMock.Verify(l => l.RecordAsync(It.IsAny<VKAICostLedgerEntry>(), It.IsAny<CancellationToken>()), Times.Once);
        _tokenBudgetMock.Verify(t => t.SettleTokensAsync(scope, "inv-auth", 50, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReportAsync_OnServerErrorAndCancelled_AppliesRecordFailureAndReleaseHalfOpenProbe()
    {
        var sut = CreateSut();

        await sut.ReportAsync(new VKAIInvocationOutcome
        {
            InvocationId = "inv-500",
            AttemptNo = 1,
            ConnectionId = "conn-1",
            IsSuccess = false,
            FailureKind = VKAIFailureKind.ServerError,
            HttpStatusCode = 500
        });

        _cbMock.Verify(cb => cb.RecordOutcome(
            "conn-1",
            false,
            null,
            "ServerError",
            TimeSpan.FromSeconds(30),
            3,
            0.5,
            20,
            TimeSpan.FromSeconds(15)), Times.Once);

        await sut.ReportAsync(new VKAIInvocationOutcome
        {
            InvocationId = "inv-cancel",
            AttemptNo = 1,
            ConnectionId = "conn-1",
            IsSuccess = false,
            FailureKind = VKAIFailureKind.Cancelled
        });

        _cbMock.Verify(cb => cb.ReleaseHalfOpenProbe("conn-1"), Times.Once);
    }

    [Fact]
    public async Task ReportAsync_WhenConnectionNotInPool_UsesSyntheticConnectionAndSwallowsObserverExceptions()
    {
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>(Array.Empty<VKAIConnection>()));
        _ledgerMock.Setup(l => l.RecordAsync(It.IsAny<VKAICostLedgerEntry>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("ledger down"));
        _tokenBudgetMock.Setup(t => t.SettleTokensAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("budget down"));

        var outcome = new VKAIInvocationOutcome
        {
            InvocationId = "inv-syn",
            AttemptNo = 1,
            ConnectionId = VKAIModelIds.OpenAI.Gpt6Luna,
            IsSuccess = true,
            ScopeKey = new VKAIScopeKey("t1"),
            InputTokens = 10,
            OutputTokens = 5
        };

        // Must never throw out of ReportAsync (SYN-01)
        await FluentActions.Invoking(() => CreateSut().ReportAsync(outcome).AsTask())
            .Should().NotThrowAsync();
    }
}
