using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using VK.Blocks.AI.Synapse.EFCore.Cost.Internal;
using VK.Blocks.AI.Synapse.EFCore.Quota.Internal;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.Testing.EntityFramework;
using VK.Blocks.Testing.EntityFramework.Sqlite;
using Xunit;

namespace VK.Blocks.AI.Synapse.EFCore.UnitTests;

public sealed class AICostAndQuotaTests : IAsyncLifetime
{
    private readonly VKEfCoreFixture<TestSynapseDbContext> _fixture;
    private readonly IVKTenantContext _tenantContext = Substitute.For<IVKTenantContext>();
    private ServiceProvider _serviceProvider = null!;

    public AICostAndQuotaTests()
    {
#pragma warning disable CA2000
        _fixture = new VKEfCoreFixture<TestSynapseDbContext>(new VKSqliteDatabaseProvider());
#pragma warning restore CA2000
        _tenantContext.IsResolved.Returns(true);
        _tenantContext.TenantId.Returns(new VKTenantId(Guid.Parse("11111111-1111-1111-1111-111111111111")));
    }

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        var services = new ServiceCollection();
        services.AddScoped<DbContext>(_ => _fixture.CreateDbContext());
        services.AddScoped<IVKTenantContext>(_ => _tenantContext);
        _serviceProvider = services.BuildServiceProvider();
    }

    public async Task DisposeAsync()
    {
        if (_serviceProvider is not null)
        {
            await _serviceProvider.DisposeAsync();
        }
        await _fixture.DisposeAsync();
    }

    private AICostLedger CreateLedger() => new(
        _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
        TimeProvider.System,
        NullLogger<AICostLedger>.Instance);

    private AICumulativeQuotaStore CreateQuotaStore() => new(
        _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
        TimeProvider.System,
        NullLogger<AICumulativeQuotaStore>.Instance);

    private static VKAICostLedgerEntry MakeEntry(
        string invocationId,
        string scopeKey,
        decimal? pricedAmount,
        string? sessionId = "sess-1",
        DateTimeOffset? recordedAt = null)
    {
        return new VKAICostLedgerEntry
        {
            InvocationId = invocationId,
            AttemptNo = 1,
            ScopeKey = new VKAIScopeKey(scopeKey),
            Tags = new VKAICorrelationTags { SessionId = sessionId, TraceId = "trace-1" },
            Provider = "Gemini",
            ModelId = "gemini-2.5-pro",
            Cost = pricedAmount.HasValue ? VKAICostResult.Priced(pricedAmount.Value) : VKAICostResult.Unpriced,
            Usage = new VKAIUsageMetrics
            {
                PromptTokens = 100,
                CompletionTokens = 50,
                Duration = TimeSpan.FromMilliseconds(250),
                EstimatedCost = pricedAmount ?? 0m
            },
            RecordedAt = recordedAt ?? new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero)
        };
    }

    [Fact]
    public async Task CostLedger_RecordAsync_ShouldDeduplicateByInvocationIdAndAggregatePricedOnly()
    {
        var ledger = CreateLedger();
        var scope = new VKAIScopeKey("tenant:tenant-a");
        var t0 = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

        Assert.True(await ledger.RecordAsync(MakeEntry("inv-1", scope.Value, 0.12m, "sess-1", t0)));
        // Duplicate InvocationId must be idempotently ignored
        Assert.False(await ledger.RecordAsync(MakeEntry("inv-1", scope.Value, 0.12m, "sess-1", t0)));
        Assert.True(await ledger.RecordAsync(MakeEntry("inv-2", scope.Value, 0.08m, "sess-1", t0.AddMinutes(1))));
        Assert.True(await ledger.RecordAsync(MakeEntry("inv-3", scope.Value, null, "sess-1", t0.AddMinutes(2))));
        Assert.True(await ledger.RecordAsync(MakeEntry("inv-4", scope.Value, 0.50m, "sess-2", t0.AddMinutes(3))));

        var totalSess1 = await ledger.GetTotalCostAsync(scope, new VKAICorrelationTags { SessionId = "sess-1" });
        Assert.Equal(0.20m, totalSess1);

        var totalAll = await ledger.GetTotalCostAsync(scope);
        Assert.Equal(0.70m, totalAll);

        var entriesSess1 = await ledger.GetEntriesAsync(scope, new VKAICorrelationTags { SessionId = "sess-1" });
        Assert.Equal(3, entriesSess1.Count);
        Assert.Equal("inv-3", entriesSess1[0].InvocationId);
        Assert.False(entriesSess1[0].Cost.IsPriced);
    }

    [Fact]
    public async Task CumulativeQuotaStore_ShouldInsertThenAtomicallyIncrementAndClampNegativeInputs()
    {
        var store = CreateQuotaStore();
        var scope = new VKAIScopeKey("tenant:tenant-a:user-1");

        var initial = await store.GetUsageAsync(scope);
        Assert.Equal(0L, initial.TotalTokens);
        Assert.Equal(0m, initial.TotalCost);

        await store.RecordUsageAsync(scope, tokens: 1200, cost: 0.05m);
        await store.RecordUsageAsync(scope, tokens: 800, cost: 0.03m);
        // Negative inputs must be clamped to zero
        await store.RecordUsageAsync(scope, tokens: -500, cost: -1.00m);

        var after = await store.GetUsageAsync(scope);
        Assert.Equal(2000L, after.TotalTokens);
        Assert.Equal(0.08m, after.TotalCost);
    }

    [Fact]
    public async Task CostAndQuota_WhenTenantUnresolved_ShouldShortCircuitSafely()
    {
        _tenantContext.IsResolved.Returns(false);
        var scope = new VKAIScopeKey("tenant:none");

        var ledger = CreateLedger();
        Assert.False(await ledger.RecordAsync(MakeEntry("inv-x", scope.Value, 0.1m)));
        Assert.Equal(0m, await ledger.GetTotalCostAsync(scope));
        Assert.Empty(await ledger.GetEntriesAsync(scope));

        var quota = CreateQuotaStore();
        await quota.RecordUsageAsync(scope, 100, 0.1m);
        var usage = await quota.GetUsageAsync(scope);
        Assert.Equal(0L, usage.TotalTokens);
        Assert.Equal(0m, usage.TotalCost);
    }
}
