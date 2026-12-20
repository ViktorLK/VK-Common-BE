using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI;
using VK.Blocks.AI.Psyche;
using VK.Blocks.AI.Psyche.EFCore;
using VK.Blocks.AI.Psyche.Knowledge.Internal;
using VK.Blocks.AI.Psyche.IntegrationTests.Fixtures;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.AI.Psyche.IntegrationTests.Database;

/// <summary>
/// High-concurrency integration tests verifying thread safety, compiled expression caching,
/// high-throughput pipeline execution, and EF Core optimistic concurrency tokens under stress.
/// Follows AP.01 (sealed class default), CS.01, CS.03, CS.08, and DL.01.
/// </summary>
public sealed class PsycheHighConcurrencyIntegrationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task DefaultKnowledgeMatcher_ConcurrentMatcherCompilations_ThreadSafeWithoutDuplication()
    {
        // [DL.01] Concurrency Path: 50 parallel tasks compile and invalidate matchers simultaneously without race conditions
        // Arrange
        const int taskCount = 50;
        var entries = Enumerable.Range(1, 10).Select(i =>
        {
            var id = VKKnowledgeId.New(GuidGenerator);
            var key1 = new VKKnowledgeKey { Text = $"system-keyword-{i}", MatchType = VKKnowledgeMatchType.WholeWord, CaseSensitive = false };
            var key2 = new VKKnowledgeKey { Text = $"data-{i}", MatchType = VKKnowledgeMatchType.Contains, CaseSensitive = true };

            var coordinates = new VKPromptCoordinates
            {
                Role = VKChatRole.System,
                RelativeDepth = VKPromptRelativeDepth.BeforeDirective,
                DepthPriority = 10
            };

            var payload = new VKPromptPayload
            {
                Content = $"System knowledge payload for entry {i}",
                TokenCount = 10
            };

            return VKKnowledgeEntry.Create(
                id,
                coordinates,
                payload,
                VKKnowledgeTriggerType.Keyword,
                VKKnowledgeFilterLogic.AndAny,
                keys: [key1, key2],
                name: $"ConcurrentEntry-{i}").Value!;
        }).ToList();

        // Act: Concurrently invoke GetMatcher and Invalidate across 50 tasks
        var tasks = Enumerable.Range(0, taskCount).Select(index => Task.Run(() =>
        {
            var entry = entries[index % entries.Count];
            var matcher = DefaultKnowledgeMatcher.GetMatcher(entry);

            // Verify matcher functionality
            var matchesPositive = matcher($"This text contains system-keyword-{index % entries.Count + 1} and more");
            var matchesNegative = matcher("Unrelated text without target tokens");

            matchesPositive.Should().BeTrue();
            matchesNegative.Should().BeFalse();

            // Interleave cache invalidations to stress test ConcurrentDictionary modifications
            if (index % 5 == 0)
            {
                DefaultKnowledgeMatcher.Invalidate(entry.Id);
                var recompiledMatcher = DefaultKnowledgeMatcher.GetMatcher(entry);
                recompiledMatcher.Should().NotBeNull();
            }
        })).ToArray();

        // Assert: All 50 concurrent compilations and executions complete cleanly without exceptions
        Func<Task> act = async () => await Task.WhenAll(tasks);
        await act.Should().NotThrowAsync("Concurrent matcher compilation must be thread-safe");
    }

    [Fact]
    public async Task ExecuteAsync_TwentyConcurrentPipelines_ExecutesSafelyWithoutStateCorruption()
    {
        // [DL.01] Happy Path / Stress: 20 simultaneous pipeline executions complete with deterministic outputs
        // Arrange
        const int concurrency = 20;
        TenantProvider.CurrentTenantId = VKTenantId.New(GuidGenerator);

        var tasks = Enumerable.Range(1, concurrency).Select(async index =>
        {
            using var scope = CreateScope();
            var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

            var request = new VKPsycheRequest
            {
                UserInput = $"Stress testing pipeline request number {index}",
                WeaveOnly = false,
                CorrelationId = $"worker-{index}"
            };

            var result = await pipeline.ExecuteAsync(request);
            return (Index: index, Result: result);
        }).ToList();

        // Act
        var results = await Task.WhenAll(tasks);

        // Assert: Every single concurrent pipeline execution must succeed
        results.Should().HaveCount(concurrency);
        foreach (var item in results)
        {
            item.Result.IsSuccess.Should().BeTrue($"Worker {item.Index} must succeed");
            item.Result.Value.Should().NotBeNull();
            item.Result.Value!.Messages.Should().NotBeEmpty();
            item.Result.Value.ProfilingMetrics.Should().NotBeNull();
        }
    }

    [Fact]
    public async Task ExecuteAsync_ConcurrentTurnsOnSameSession_EnforcesRowVersionOptimisticLocking()
    {
        // [DL.01] 4th Path (Infra/Conflict): Concurrent session updates detect stale RowVersion and prevent lost updates
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;
        byte[] initialVersion = [1, 0, 0, 0];

        await using (var seedDb = CreateDbContext())
        {
            seedDb.Sessions.Add(new VKPsycheSessionEntity
            {
                TenantId = tenantId,
                Id = sessionId,
                Status = VKSessionStatus.Active,
                Mode = VKSessionMode.Isolated,
                TurnCount = 1,
                RowVersion = initialVersion,
                CreatedAt = now
            });
            await seedDb.SaveChangesAsync();
        }

        // Open two separate DbContext instances simulating concurrent turns on the exact same session
        await using var db1 = CreateDbContext();
        await using var db2 = CreateDbContext();

        var session1 = await db1.Sessions.FirstAsync(s => s.Id == sessionId);
        var session2 = await db2.Sessions.FirstAsync(s => s.Id == sessionId);

        // Act: Turn 1 saves successfully with incremented RowVersion
        session1.TurnCount = 2;
        session1.RowVersion = [2, 0, 0, 0];
        await db1.SaveChangesAsync();

        // Turn 2 tries to commit with stale original RowVersion [1, 0, 0, 0]
        session2.TurnCount = 3;
        session2.RowVersion = [3, 0, 0, 0];

        Func<Task> actTurn2 = async () => await db2.SaveChangesAsync();

        // Assert: EF Core must abort the transaction and raise DbUpdateConcurrencyException
        await actTurn2.Should().ThrowAsync<DbUpdateConcurrencyException>(
            "Stale RowVersion during concurrent session turn must trigger optimistic concurrency violation");
    }
}
