using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI;
using VK.Blocks.AI.Psyche;
using VK.Blocks.AI.Psyche.EFCore;
using VK.Blocks.AI.Psyche.IntegrationTests.Fixtures;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.AI.Psyche.IntegrationTests.Pipeline;

/// <summary>
/// Integration tests verifying the fourth path of DL.01 (Infrastructure failure) and CS.03 (Cancellation):
/// atomic persistence rollback when downstream ChatEngine returns failure,
/// and clean task cancellation without leaving corrupted database state.
/// Follows AP.01 (sealed class default), CS.01, CS.03, and DL.01.
/// </summary>
public sealed class PsycheResilienceIntegrationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task ExecuteAsync_WhenChatEngineFails_ReturnsFailureWithoutPersistingPartialEchoes()
    {
        // [DL.01] Infrastructure Failure: Downstream LLM failure returns Result.Failure and prevents partial Echo persistence
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;

        await using (var db = CreateDbContext())
        {
            db.Sessions.Add(new VKPsycheSessionEntity
            {
                TenantId = tenantId,
                Id = sessionId,
                Status = VKSessionStatus.Active,
                TurnCount = 0,
                CreatedAt = now
            });
            await db.SaveChangesAsync();
        }

        ChatEngine.ClearBatches();
        var timeoutError = VKError.Timeout("AI.Provider.Timeout", "Upstream model provider gateway timed out.");
        ChatEngine.CustomResult = VKResult.Failure<VKChatResponse>(timeoutError);

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Execute mission critical prompt inquiry",
            SessionId = sessionId,
            WeaveOnly = false
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(timeoutError);

        // Verify SQLite database has ZERO partial echoes saved and TurnCount did not increment
        await using (var verifyDb = CreateDbContext())
        {
            var echoCount = await verifyDb.Echoes.CountAsync(e => e.SessionId == sessionId);
            echoCount.Should().Be(0, "Downstream LLM failure must strictly prevent saving partial echoes");

            var session = await verifyDb.Sessions.FirstAsync(s => s.Id == sessionId);
            session.TurnCount.Should().Be(0, "Session turn count must not increment upon LLM failure");
        }
    }

    [Fact]
    public async Task ExecuteAsync_WhenCancellationTokenCanceled_ThrowsOperationCanceledException()
    {
        // [DL.01 / CS.03] Cancellation: Triggered CancellationToken cancels pipeline execution cleanly
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;

        await using (var db = CreateDbContext())
        {
            db.Sessions.Add(new VKPsycheSessionEntity
            {
                TenantId = tenantId,
                Id = sessionId,
                Status = VKSessionStatus.Active,
                CreatedAt = now
            });
            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Query that gets canceled",
            SessionId = sessionId,
            WeaveOnly = false
        };

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Pre-canceled token

        // Act
        Func<Task> act = async () => await pipeline.ExecuteAsync(request, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
