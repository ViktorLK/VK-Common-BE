using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Quota.Internal;
using VK.Blocks.AI.Synapse.Resilience.Internal;
using VK.Blocks.AI.Synapse.Routing.Internal;
using VK.Blocks.AI.Synapse.UnitTests.Builders;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.Synapse.UnitTests.Routing;

public sealed class DefaultAIRoutingPolicyTests
{
    private readonly Mock<IVKAIProviderPool> _poolMock = new();
    private readonly Mock<IVKAIRouter> _routerMock = new();
    private readonly Mock<IVKAIAffinityPinStore> _pinStoreMock = new();
    private readonly Mock<IVKConnectionValidator> _validatorMock = new();
    private readonly Mock<IVKAIModelCatalog> _catalogMock = new();
    private readonly Mock<IVKAICumulativeQuotaStore> _cumulativeQuotaMock = new();
    private readonly Mock<IVKAITokenBudgetManager> _tokenBudgetMock = new();
    private readonly Mock<IVKGuidGenerator> _guidMock = new();
    private readonly Mock<IVKCircuitBreaker> _cbMock = new();
    private readonly Mock<IVKAIRateLimiter> _rateLimiterMock = new();
    private readonly IVKAIFailurePolicy _failurePolicy = new DefaultAIFailurePolicy();
    private readonly InFlightAttemptRegistry _registry = new();

    private VKRoutingOptions _routingOptions = new() { MaxFallbackAttempts = 2 };
    private VKQuotaOptions _quotaOptions = new();

    public DefaultAIRoutingPolicyTests()
    {
        _validatorMock.Setup(v => v.ValidateConnection(It.IsAny<VKAIConnection>()))
            .Returns(VKResult.Success());
        _catalogMock.Setup(c => c.GetAIModelMetadata(It.IsAny<VKAIProviderType>(), It.IsAny<string>()))
            .Returns(new VKAIModelMetadata
            {
                Provider = VKAIProviderType.OpenAI,
                ModelId = VKAIModelIds.OpenAI.Gpt6Luna,
                ContextWindowSize = 128_000,
                MaxOutputTokens = 4096,
                ToolsCapability = VKModelCapabilityState.Supported,
                StructuredOutputCapability = VKModelCapabilityState.Supported,
                DecisionsCapability = VKModelCapabilityState.Supported
            });
        _cumulativeQuotaMock.Setup(q => q.GetUsageAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VKCumulativeQuotaUsage());
        _tokenBudgetMock.Setup(t => t.ReserveTokensAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success());
        _tokenBudgetMock.Setup(t => t.ReleaseTokensAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success());
        _guidMock.Setup(g => g.Create()).Returns(() => Guid.NewGuid());
        _cbMock.Setup(cb => cb.GetSnapshot(It.IsAny<string>()))
            .Returns((string id) => new VKCircuitHealthSnapshot { Key = id, State = VKCircuitState.Closed });
        _cbMock.Setup(cb => cb.IsAllowed(It.IsAny<string>())).Returns(true);
        _routerMock.Setup(r => r.ResolveCandidatesAsync(It.IsAny<VKAIRouteArgs>(), It.IsAny<IReadOnlyList<VKAIConnection>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VKAIRouteArgs _, IReadOnlyList<VKAIConnection> pool, CancellationToken _) => VKResult.Success(pool));
        _rateLimiterMock.Setup(r => r.AcquireLeaseAsync(It.IsAny<VKAIConnection>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VKAIConnection c, string resId, int _, CancellationToken _) => CreateMockLease(c.Id, resId, isAcquired: true).Object);
    }

    private DefaultAIRoutingPolicy CreateSut(IVKAITokenBudgetManager? tokenBudgetOverride = null) =>
        new(
            _poolMock.Object,
            _routerMock.Object,
            _pinStoreMock.Object,
            _validatorMock.Object,
            _routingOptions,
            _quotaOptions,
            _catalogMock.Object,
            _cumulativeQuotaMock.Object,
            tokenBudgetOverride ?? _tokenBudgetMock.Object,
            _guidMock.Object,
            _cbMock.Object,
            _rateLimiterMock.Object,
            _failurePolicy,
            _registry,
            NullLogger<DefaultAIRoutingPolicy>.Instance);

    private static Mock<IVKAICapacityLease> CreateMockLease(string connectionId, string? reservationId, bool isAcquired, TimeSpan? retryAfter = null)
    {
        var mock = new Mock<IVKAICapacityLease>();
        mock.SetupGet(l => l.IsAcquired).Returns(isAcquired);
        mock.SetupGet(l => l.ConnectionId).Returns(connectionId);
        mock.SetupGet(l => l.ReservationId).Returns(reservationId);
        mock.SetupGet(l => l.RetryAfter).Returns(retryAfter);
        return mock;
    }

    [Fact]
    public void IsNoOp_ReturnsFalse()
    {
        CreateSut().IsNoOp.Should().BeFalse();
    }

    [Fact]
    public async Task DecideAsync_WhenProfileUnknown_ReturnsProviderNotFound()
    {
        _routingOptions = new VKRoutingOptions
        {
            Profiles = [new VKAIProfile { Name = "chat", CandidateConnectionIds = ["c1"] }]
        };

        var result = await CreateSut().DecideAsync(new VKAIRouteRequest { Profile = "missing" });

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKAISynapseErrors.ProviderNotFound.Code);
    }

    [Fact]
    public async Task DecideAsync_WhenPoolEmptyOrFails_ReturnsExpectedError()
    {
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>(Array.Empty<VKAIConnection>()));

        var emptyResult = await CreateSut().DecideAsync(new VKAIRouteRequest { Profile = "default" });
        emptyResult.IsFailure.Should().BeTrue();
        emptyResult.FirstError.Code.Should().Be(VKAISynapseErrors.NoConnectionConfigured.Code);

        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<IReadOnlyList<VKAIConnection>>(VKAISynapseErrors.PlatformServiceUnavailable));

        var failResult = await CreateSut().DecideAsync(new VKAIRouteRequest { Profile = "default" });
        failResult.IsFailure.Should().BeTrue();
        failResult.FirstError.Code.Should().Be(VKAISynapseErrors.PlatformServiceUnavailable.Code);
    }

    [Fact]
    public async Task DecideAsync_UsesAffinityPinAndFiltersByCatalogCapabilities()
    {
        var cGood = new VKAIConnectionBuilder().WithId("c-good").WithModelId("good-model").Build();
        var cDeprecated = new VKAIConnectionBuilder().WithId("c-dep").WithModelId("dep-model").Build();
        var cNoTools = new VKAIConnectionBuilder().WithId("c-notools").WithModelId("notools-model").Build();
        var cNoStruct = new VKAIConnectionBuilder().WithId("c-nostruct").WithModelId("nostruct-model").Build();
        var cNoDecisions = new VKAIConnectionBuilder().WithId("c-nodec").WithModelId("nodec-model").Build();
        var cSmallCtx = new VKAIConnectionBuilder().WithId("c-small").WithModelId("small-model").Build();
        var cInvalid = new VKAIConnectionBuilder().WithId("c-invalid").WithModelId("good-model").Build();

        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>(
                [cGood, cDeprecated, cNoTools, cNoStruct, cNoDecisions, cSmallCtx, cInvalid]));

        _catalogMock.Setup(c => c.GetAIModelMetadata(It.IsAny<VKAIProviderType>(), "dep-model"))
            .Returns(new VKAIModelMetadata { Provider = VKAIProviderType.OpenAI, ModelId = "dep-model", ContextWindowSize = 128_000, MaxOutputTokens = 4096, IsDeprecated = true });
        _catalogMock.Setup(c => c.GetAIModelMetadata(It.IsAny<VKAIProviderType>(), "notools-model"))
            .Returns(new VKAIModelMetadata { Provider = VKAIProviderType.OpenAI, ModelId = "notools-model", ContextWindowSize = 128_000, MaxOutputTokens = 4096, ToolsCapability = VKModelCapabilityState.Unsupported });
        _catalogMock.Setup(c => c.GetAIModelMetadata(It.IsAny<VKAIProviderType>(), "nostruct-model"))
            .Returns(new VKAIModelMetadata { Provider = VKAIProviderType.OpenAI, ModelId = "nostruct-model", ContextWindowSize = 128_000, MaxOutputTokens = 4096, StructuredOutputCapability = VKModelCapabilityState.Unsupported });
        _catalogMock.Setup(c => c.GetAIModelMetadata(It.IsAny<VKAIProviderType>(), "nodec-model"))
            .Returns(new VKAIModelMetadata { Provider = VKAIProviderType.OpenAI, ModelId = "nodec-model", ContextWindowSize = 128_000, MaxOutputTokens = 4096, DecisionsCapability = VKModelCapabilityState.Unsupported });
        _catalogMock.Setup(c => c.GetAIModelMetadata(It.IsAny<VKAIProviderType>(), "small-model"))
            .Returns(new VKAIModelMetadata { Provider = VKAIProviderType.OpenAI, ModelId = "small-model", ContextWindowSize = 1000, MaxOutputTokens = 512, DecisionsCapability = VKModelCapabilityState.Supported });

        _validatorMock.Setup(v => v.ValidateConnection(It.Is<VKAIConnection>(c => c.Id == "c-invalid")))
            .Returns(VKResult.Failure(VKAISynapseErrors.UnauthorizedConnection));

        _pinStoreMock.Setup(p => p.GetPinnedConnectionAsync("run-42", It.IsAny<CancellationToken>()))
            .ReturnsAsync("c-good");

        VKAIRouteArgs? capturedArgs = null;
        _routerMock.Setup(r => r.ResolveCandidatesAsync(It.IsAny<VKAIRouteArgs>(), It.IsAny<IReadOnlyList<VKAIConnection>>(), It.IsAny<CancellationToken>()))
            .Callback<VKAIRouteArgs, IEnumerable<VKAIConnection>, CancellationToken>((a, _, _) => capturedArgs = a)
            .ReturnsAsync((VKAIRouteArgs _, IReadOnlyList<VKAIConnection> pool, CancellationToken _) => VKResult.Success(pool));

        var req = new VKAIRouteRequest
        {
            Profile = "default",
            RequiresTools = true,
            RequiresStructuredOutput = true,
            RequiresDecisions = true,
            EstimatedContextTokens = 2000,
            CorrelationTags = new VKAICorrelationTags { RunId = "run-42" }
        };

        var result = await CreateSut().DecideAsync(req);

        result.IsSuccess.Should().BeTrue();
        result.Value.Candidates.Should().ContainSingle(c => c.ConnectionId == "c-good");
        capturedArgs.Should().NotBeNull();
        capturedArgs!.PreferredConnectionId.Should().Be("c-good");
        capturedArgs.AffinityKey.Should().Be("run-42");
    }

    [Fact]
    public async Task DecideAsync_WhenCumulativeQuotaExceeded_RejectsOrDowngrades()
    {
        var cPrimary = new VKAIConnectionBuilder().WithId("c-primary").Build();
        var cFallback = new VKAIConnectionBuilder().WithId("c-fallback").Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([cPrimary, cFallback]));

        _routingOptions = new VKRoutingOptions
        {
            Profiles =
            [
                new VKAIProfile { Name = "pro", CandidateConnectionIds = ["c-primary"], FallbackProfileName = "mini" },
                new VKAIProfile { Name = "mini", CandidateConnectionIds = ["c-fallback"] }
            ]
        };
        _quotaOptions = new VKQuotaOptions
        {
            MaxCumulativeTokens = 1000,
            ExceededBehavior = VKQuotaExceededBehavior.Reject
        };
        _cumulativeQuotaMock.Setup(q => q.GetUsageAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VKCumulativeQuotaUsage { TotalTokens = 1200, TotalCost = 0m });

        var req = new VKAIRouteRequest { Profile = "pro", ScopeKey = new VKAIScopeKey("t1") };

        var rejected = await CreateSut().DecideAsync(req);
        rejected.IsFailure.Should().BeTrue();
        rejected.FirstError.Code.Should().Be(VKAISynapseErrors.QuotaExceeded.Code);

        // Switch to Downgrade
        _quotaOptions = new VKQuotaOptions
        {
            MaxCumulativeTokens = 1000,
            ExceededBehavior = VKQuotaExceededBehavior.Downgrade
        };

        var downgraded = await CreateSut().DecideAsync(req);
        downgraded.IsSuccess.Should().BeTrue();
        downgraded.Value.ProfileName.Should().Be("mini");
        downgraded.Value.Candidates.Should().ContainSingle(c => c.ConnectionId == "c-fallback");
    }

    [Fact]
    public async Task DecideAsync_WhenDowngradedProfileFailsCapabilities_ReturnsCapabilityMismatchOnDowngrade()
    {
        var cFallback = new VKAIConnectionBuilder().WithId("c-fallback").WithModelId("no-tools").Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([cFallback]));
        _catalogMock.Setup(c => c.GetAIModelMetadata(It.IsAny<VKAIProviderType>(), "no-tools"))
            .Returns(new VKAIModelMetadata { Provider = VKAIProviderType.OpenAI, ModelId = "no-tools", ContextWindowSize = 128_000, MaxOutputTokens = 4096, ToolsCapability = VKModelCapabilityState.Unsupported });

        _routingOptions = new VKRoutingOptions
        {
            Profiles =
            [
                new VKAIProfile { Name = "pro", CandidateConnectionIds = ["c-primary"], FallbackProfileName = "mini" },
                new VKAIProfile { Name = "mini", CandidateConnectionIds = ["c-fallback"] }
            ]
        };
        _quotaOptions = new VKQuotaOptions
        {
            MaxCumulativeCost = 5m,
            ExceededBehavior = VKQuotaExceededBehavior.Downgrade
        };
        _cumulativeQuotaMock.Setup(q => q.GetUsageAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VKCumulativeQuotaUsage { TotalTokens = 100, TotalCost = 10m });

        var req = new VKAIRouteRequest
        {
            Profile = "pro",
            ScopeKey = new VKAIScopeKey("t1"),
            RequiresTools = true
        };

        var result = await CreateSut().DecideAsync(req);
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKAISynapseErrors.CapabilityMismatchOnDowngrade.Code);
    }

    [Fact]
    public async Task SelectCandidateAsync_AcquiresLeaseAndReleasesUnobservedProbeAndTokensOnDispose()
    {
        var conn = new VKAIConnectionBuilder().WithId("c1").Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([conn]));
        _cbMock.Setup(cb => cb.GetSnapshot("c1"))
            .Returns(new VKCircuitHealthSnapshot { Key = "c1", State = VKCircuitState.HalfOpen });
        _cbMock.Setup(cb => cb.IsAllowed("c1")).Returns(true);

        var innerLease = CreateMockLease("c1", "r1", isAcquired: true);
        _rateLimiterMock.Setup(r => r.AcquireLeaseAsync(conn, It.IsAny<string>(), 500, It.IsAny<CancellationToken>()))
            .ReturnsAsync(innerLease.Object);

        var scope = new VKAIScopeKey("t1");
        var req = new VKAIRouteRequest
        {
            Profile = "default",
            ScopeKey = scope,
            EstimatedContextTokens = 500
        };

        var result = await CreateSut().SelectCandidateAsync(req);

        result.IsSuccess.Should().BeTrue();
        result.Value.Candidate.ConnectionId.Should().Be("c1");
        result.Value.AttemptNo.Should().Be(1);
        result.Value.Lease.IsAcquired.Should().BeTrue();
        result.Value.Lease.ConnectionId.Should().Be("c1");

        // Dispose without MarkObserved -> should release half-open probe & tokens asynchronously
        result.Value.Lease.Dispose();
        result.Value.Lease.Dispose(); // idempotent

        innerLease.Verify(l => l.Dispose(), Times.Once);
        _cbMock.Verify(cb => cb.ReleaseHalfOpenProbe("c1"), Times.Once);
        _tokenBudgetMock.Verify(t => t.ReleaseTokensAsync(scope, It.IsAny<string>(), CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task SelectCandidateAsync_WhenObservedBeforeDispose_DoesNotReleaseProbeOrTokens()
    {
        var conn = new VKAIConnectionBuilder().WithId("c1").Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([conn]));
        _cbMock.Setup(cb => cb.GetSnapshot("c1"))
            .Returns(new VKCircuitHealthSnapshot { Key = "c1", State = VKCircuitState.HalfOpen });

        var scope = new VKAIScopeKey("t1");
        var req = new VKAIRouteRequest { Profile = "default", ScopeKey = scope, EstimatedContextTokens = 200 };

        var result = await CreateSut().SelectCandidateAsync(req);
        result.IsSuccess.Should().BeTrue();

        _registry.MarkObserved(result.Value.Lease.ReservationId);
        result.Value.Lease.Dispose();

        _cbMock.Verify(cb => cb.ReleaseHalfOpenProbe(It.IsAny<string>()), Times.Never);
        _tokenBudgetMock.Verify(t => t.ReleaseTokensAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SelectCandidateAsync_WithSyncTokenBudgetManager_ReleasesSynchronouslyOnUnobservedDispose()
    {
        var conn = new VKAIConnectionBuilder().WithId("c1").Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([conn]));

        using var realBudget = new DefaultAITokenBudgetManager(new VKQuotaOptions { DefaultTokensPerMinute = 1000 });
        var scope = new VKAIScopeKey("t-sync");
        var req = new VKAIRouteRequest { Profile = "default", ScopeKey = scope, EstimatedContextTokens = 600 };

        var result = await CreateSut(realBudget).SelectCandidateAsync(req);
        result.IsSuccess.Should().BeTrue();

        // Unobserved dispose releases reserved 600 tokens synchronously
        result.Value.Lease.Dispose();

        // Now another 600 reservation should succeed
        var second = await realBudget.ReserveTokensAsync(scope, "r-2", 600);
        second.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task SelectCandidateAsync_WhenAllCandidatesRateLimited_ReturnsRateLimitExceededWithShortestRetryAfter()
    {
        var c1 = new VKAIConnectionBuilder().WithId("c1").Build();
        var c2 = new VKAIConnectionBuilder().WithId("c2").Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([c1, c2]));

        _cbMock.Setup(cb => cb.GetSnapshot("c1"))
            .Returns(new VKCircuitHealthSnapshot { Key = "c1", State = VKCircuitState.HalfOpen });
        _rateLimiterMock.Setup(r => r.AcquireLeaseAsync(c1, It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateMockLease("c1", "r1", isAcquired: false, retryAfter: TimeSpan.FromSeconds(10)).Object);
        _rateLimiterMock.Setup(r => r.AcquireLeaseAsync(c2, It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateMockLease("c2", "r2", isAcquired: false, retryAfter: TimeSpan.FromSeconds(3)).Object);

        var result = await CreateSut().SelectCandidateAsync(new VKAIRouteRequest { Profile = "default" });

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKAISynapseErrors.RateLimitExceeded.Code);
        _cbMock.Verify(cb => cb.ReleaseHalfOpenProbe("c1"), Times.Once);
    }

    [Fact]
    public async Task SelectCandidateAsync_WhenTokenBudgetFailsAndDowngradeEnabled_DowngradesToFallbackProfile()
    {
        var cPrimary = new VKAIConnectionBuilder().WithId("c-primary").Build();
        var cFallback = new VKAIConnectionBuilder().WithId("c-fallback").Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([cPrimary, cFallback]));

        _routingOptions = new VKRoutingOptions
        {
            Profiles =
            [
                new VKAIProfile { Name = "pro", CandidateConnectionIds = ["c-primary"], FallbackProfileName = "mini" },
                new VKAIProfile { Name = "mini", CandidateConnectionIds = ["c-fallback"] }
            ]
        };
        _quotaOptions = new VKQuotaOptions { ExceededBehavior = VKQuotaExceededBehavior.Downgrade };
        _tokenBudgetMock.Setup(t => t.ReserveTokensAsync(It.IsAny<VKAIScopeKey>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure(VKAISynapseErrors.QuotaExceeded));

        var req = new VKAIRouteRequest
        {
            Profile = "pro",
            ScopeKey = new VKAIScopeKey("t1"),
            EstimatedContextTokens = 500
        };

        var result = await CreateSut().SelectCandidateAsync(req);

        result.IsSuccess.Should().BeTrue();
        result.Value.Candidate.ConnectionId.Should().Be("c-fallback");
        result.Value.Decision.ProfileName.Should().Be("mini");
    }

    [Fact]
    public async Task SelectCandidateAsync_WhenCircuitOpenOrHalfOpenDenied_SkipsCandidate()
    {
        var c1 = new VKAIConnectionBuilder().WithId("c1").Build();
        var c2 = new VKAIConnectionBuilder().WithId("c2").Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([c1, c2]));

        _cbMock.Setup(cb => cb.GetSnapshot("c1"))
            .Returns(new VKCircuitHealthSnapshot { Key = "c1", State = VKCircuitState.Open, CooldownUntil = DateTimeOffset.UtcNow.AddMinutes(1) });
        _cbMock.Setup(cb => cb.GetSnapshot("c2"))
            .Returns(new VKCircuitHealthSnapshot { Key = "c2", State = VKCircuitState.HalfOpen });
        _cbMock.Setup(cb => cb.IsAllowed("c2")).Returns(false);

        var result = await CreateSut().SelectCandidateAsync(new VKAIRouteRequest { Profile = "default" });

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKAISynapseErrors.NoAvailableProvider.Code);
    }

    [Fact]
    public async Task SelectNextCandidateAsync_EnforcesSafetyGuards()
    {
        var decision = CreateTwoCandidateDecision(allowCrossProvider: true);
        var originalReq = new VKAIRouteRequest { Profile = "default" };
        var sut = CreateSut();

        // 1. FirstChunkCommitted -> StreamInterrupted
        var committed = await sut.SelectNextCandidateAsync(new VKAIFailoverRequest
        {
            OriginalRequest = originalReq,
            Decision = decision,
            ExcludedConnectionIds = ["c1"],
            LastFailure = new VKAIInvocationOutcome { InvocationId = "i1", ConnectionId = "c1", IsSuccess = false, FirstChunkCommitted = true }
        });
        committed.FirstError.Code.Should().Be(VKAIErrors.StreamInterrupted.Code);

        // 2. HasToolSideEffects -> OutcomeUnknown
        var sideEffects = await sut.SelectNextCandidateAsync(new VKAIFailoverRequest
        {
            OriginalRequest = originalReq,
            Decision = decision,
            ExcludedConnectionIds = ["c1"],
            LastFailure = new VKAIInvocationOutcome { InvocationId = "i1", ConnectionId = "c1", IsSuccess = false, HasToolSideEffects = true }
        });
        sideEffects.FirstError.Code.Should().Be(VKAIErrors.OutcomeUnknown.Code);

        // 3. TerminalRejected -> ServiceUnavailable
        var terminal = await sut.SelectNextCandidateAsync(new VKAIFailoverRequest
        {
            OriginalRequest = originalReq,
            Decision = decision,
            ExcludedConnectionIds = ["c1"],
            LastFailure = new VKAIInvocationOutcome { InvocationId = "i1", ConnectionId = "c1", IsSuccess = false, FailureDisposition = VKAIFailureDisposition.TerminalRejected }
        });
        terminal.FirstError.Code.Should().Be(VKAIErrors.ServiceUnavailable.Code);

        // 4. Non-switchable failure kind (BadRequest) -> ServiceUnavailable
        var badReq = await sut.SelectNextCandidateAsync(new VKAIFailoverRequest
        {
            OriginalRequest = originalReq,
            Decision = decision,
            ExcludedConnectionIds = ["c1"],
            LastFailure = new VKAIInvocationOutcome { InvocationId = "i1", ConnectionId = "c1", IsSuccess = false, FailureKind = VKAIFailureKind.BadRequest }
        });
        badReq.FirstError.Code.Should().Be(VKAIErrors.ServiceUnavailable.Code);

        // 5. NextAttemptNo exceeds MaxAttempts -> NoAvailableProvider
        var exhausted = await sut.SelectNextCandidateAsync(new VKAIFailoverRequest
        {
            OriginalRequest = originalReq,
            Decision = decision,
            ExcludedConnectionIds = ["c1"],
            NextAttemptNo = 5,
            LastFailure = new VKAIInvocationOutcome { InvocationId = "i1", ConnectionId = "c1", IsSuccess = false, FailureKind = VKAIFailureKind.ServerError }
        });
        exhausted.FirstError.Code.Should().Be(VKAISynapseErrors.NoAvailableProvider.Code);
    }

    [Fact]
    public async Task SelectNextCandidateAsync_SelectsNextCandidateAndRespectsCrossProviderFlag()
    {
        var c1 = new VKAIConnectionBuilder().WithId("c1").WithProvider(VKAIProviderType.OpenAI).Build();
        var c2 = new VKAIConnectionBuilder().WithId("c2").WithProvider(VKAIProviderType.Anthropic).Build();
        _poolMock.Setup(p => p.GetAvailablePoolAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyList<VKAIConnection>>([c1, c2]));

        var originalReq = new VKAIRouteRequest { Profile = "default", CorrelationTags = new VKAICorrelationTags { TraceId = "tr-1" } };
        var failure = new VKAIInvocationOutcome
        {
            InvocationId = "inv-1",
            AttemptNo = 1,
            ConnectionId = "c1",
            IsSuccess = false,
            FailureKind = VKAIFailureKind.ServerError,
            HttpStatusCode = 503
        };

        // Cross-provider disallowed -> c2 (Anthropic) skipped -> NoAvailableProvider
        var sameProviderOnly = await CreateSut().SelectNextCandidateAsync(new VKAIFailoverRequest
        {
            OriginalRequest = originalReq,
            Decision = CreateTwoCandidateDecision(allowCrossProvider: false),
            ExcludedConnectionIds = Array.Empty<string>(),
            LastFailure = failure
        });
        sameProviderOnly.IsFailure.Should().BeTrue();
        sameProviderOnly.FirstError.Code.Should().Be(VKAISynapseErrors.NoAvailableProvider.Code);

        // Cross-provider allowed -> selects c2
        var crossProvider = await CreateSut().SelectNextCandidateAsync(new VKAIFailoverRequest
        {
            OriginalRequest = originalReq,
            Decision = CreateTwoCandidateDecision(allowCrossProvider: true),
            ExcludedConnectionIds = Array.Empty<string>(),
            LastFailure = failure
        });
        crossProvider.IsSuccess.Should().BeTrue();
        crossProvider.Value.Candidate.ConnectionId.Should().Be("c2");
        crossProvider.Value.AttemptNo.Should().Be(2);
    }

    private static VKAIRouteDecision CreateTwoCandidateDecision(bool allowCrossProvider) => new()
    {
        Candidates =
        [
            new VKAIRouteCandidate { ConnectionId = "c1", Provider = "OpenAI", ModelId = "gpt-4o" },
            new VKAIRouteCandidate { ConnectionId = "c2", Provider = "Anthropic", ModelId = "claude-3-5" }
        ],
        MaxFailoverAttempts = 1,
        AllowCrossProviderFailover = allowCrossProvider
    };
}
