using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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

namespace VK.Blocks.AI.Psyche.IntegrationTests.Coordination;

/// <summary>
/// Integration tests verifying cross-module coordination between AI.Psyche,
/// VK.Blocks.AI (Tokenics / Chat), VK.Blocks.Persistence.EFCore (UnitOfWork), and OpenTelemetry.
/// Follows AP.01 (sealed class default), CS.01, CS.03, and DL.01.
/// </summary>
public sealed class PsycheMultiModuleCoordinationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task ExecuteAsync_WithRealTokenCounter_TruncatesEchoesAccuratelyBasedOnBpeTokens()
    {
        // [DL.01] Happy Path: AI.Psyche coordinates with AI.Tokenics IVKTokenCounter to calculate tokens and prune history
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

            // Seed 4 turns (8 echoes)
            for (int i = 0; i < 4; i++)
            {
                db.Echoes.Add(new VKPsycheEchoEntity
                {
                    TenantId = tenantId,
                    Id = VKEchoId.New(GuidGenerator),
                    SessionId = sessionId,
                    Role = VKChatRole.User,
                    Content = $"Coordination question turn #{i + 1} detailing high-performance microservices",
                    TokenCount = 20,
                    CreatedAt = now.AddMinutes(-10 + i * 2)
                });

                db.Echoes.Add(new VKPsycheEchoEntity
                {
                    TenantId = tenantId,
                    Id = VKEchoId.New(GuidGenerator),
                    SessionId = sessionId,
                    Role = VKChatRole.Assistant,
                    Content = $"Coordination reply turn #{i + 1} describing distributed consensus and idempotency",
                    TokenCount = 25,
                    CreatedAt = now.AddMinutes(-9 + i * 2)
                });
            }

            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "What was my last question?",
            SessionId = sessionId,
            WeaveOnly = true
        }.WithArgs(new VKWeavingArgs
        {
            MaxContextBudget = 400,
            ResponseReservedTokens = 50
        });

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var messages = result.Value!.Messages;

        // Oldest Turn #1 must be pruned by Tokenics budget evaluator
        messages.Any(m => m.Content.Contains("Coordination question turn #1")).Should().BeFalse();
        // Most recent Turn #4 must be retained
        messages.Any(m => m.Content.Contains("Coordination question turn #4")).Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_UnitOfWorkCoordination_CommitsAllChangesAtomically()
    {
        // [DL.01] Happy Path: Full turn coordinates with IVKUnitOfWork to commit session updates and echoes atomically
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
        ChatEngine.ReplyContent = "Atomically committed reply message.";

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Atomic persistence test inquiry",
            SessionId = sessionId,
            WeaveOnly = false
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();

        await using (var verifyDb = CreateDbContext())
        {
            var session = await verifyDb.Sessions.FirstAsync(s => s.Id == sessionId);
            session.TurnCount.Should().Be(1);
            session.LastActivityAt.Should().NotBeNull();

            var echoes = await verifyDb.Echoes.Where(e => e.SessionId == sessionId).ToListAsync();
            echoes.Should().HaveCount(2);
            echoes[0].Content.Should().Be("Atomic persistence test inquiry");
            echoes[1].Content.Should().Be("Atomically committed reply message.");
        }
    }

    [Fact]
    public async Task ExecuteAsync_TelemetryTrace_PropagatesOpenTelemetryActivityAndTags()
    {
        // [DL.01 / Observability] Happy Path: OpenTelemetry activity listener captures pipeline execution activity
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

        var startedActivities = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("VK.Blocks.AI.Psyche", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = activity =>
            {
                lock (startedActivities)
                {
                    startedActivities.Add(activity);
                }
            }
        };
        ActivitySource.AddActivityListener(listener);

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Telemetry trace propagation check",
            SessionId = sessionId,
            WeaveOnly = true
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();

        lock (startedActivities)
        {
            var pipelineActivity = startedActivities.FirstOrDefault(a => a.OperationName == "psyche.pipeline.execute");
            pipelineActivity.Should().NotBeNull("Pipeline execution root activity must be emitted");
            pipelineActivity!.GetTagItem("gen_ai.system")?.ToString().Should().Be("psyche");
            pipelineActivity.GetTagItem("session.id")?.ToString().Should().Be(sessionId.Value.ToString());
        }
    }
}
