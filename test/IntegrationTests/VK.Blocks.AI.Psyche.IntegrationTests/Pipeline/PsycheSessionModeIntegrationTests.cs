using System;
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
using VK.Blocks.Persistence;
using Xunit;

namespace VK.Blocks.AI.Psyche.IntegrationTests.Pipeline;

/// <summary>
/// Integration tests verifying the Session feature slice across execution modes:
/// Sandbox mode (trial execution with zero persistence pollution),
/// Continuous mode (hierarchical parent-child conversation history inheritance),
/// and fast-fail error handling for non-existent sessions.
/// Follows AP.01 (sealed class default), CS.01, CS.03, and DL.01.
/// </summary>
public sealed class PsycheSessionModeIntegrationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task ExecuteAsync_SandboxSessionMode_ExecutesLLMBypassingEchoSaveAndTurnIncrement()
    {
        // [DL.01] Happy Path / Boundary: Sandbox mode executes LLM but strictly bypasses Echo persistence and TurnCount increment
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
                Mode = VKSessionMode.Isolated,
                IsSandbox = true,
                TurnCount = 0,
                CreatedAt = now
            });
            await db.SaveChangesAsync();
        }

        ChatEngine.ClearBatches();
        ChatEngine.ReplyContent = "Sandbox evaluation response from model.";

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Can you simulate this scenario without saving history?",
            SessionId = sessionId,
            WeaveOnly = false
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();
        result.Value!.ChatResponse!.Message.Content.Should().Be("Sandbox evaluation response from model.");

        // Downstream LLM ChatEngine was invoked
        ChatEngine.ReceivedMessageBatches.Should().HaveCount(1);

        // SQLite store must NOT have any echoes saved, and TurnCount must remain 0
        await using (var verifyDb = CreateDbContext())
        {
            var echoCount = await verifyDb.Echoes.CountAsync(e => e.SessionId == sessionId);
            echoCount.Should().Be(0, "Sandbox mode must not persist dialogue echoes");

            var session = await verifyDb.Sessions.FirstAsync(s => s.Id == sessionId);
            session.TurnCount.Should().Be(0, "Sandbox mode must not increment session TurnCount");
            session.IsSandbox.Should().BeTrue();
        }
    }

    [Fact]
    public async Task ExecuteAsync_ContinuousSession_InheritsParentSessionEchoTraces()
    {
        // [DL.01] Happy Path: Continuous mode automatically traces and prepends parent session echo history
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var parentSessionId = VKSessionId.New(GuidGenerator);
        var childSessionId = VKSessionId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;

        await using (var db = CreateDbContext())
        {
            // Parent session with Continuous mode
            db.Sessions.Add(new VKPsycheSessionEntity
            {
                TenantId = tenantId,
                Id = parentSessionId,
                Status = VKSessionStatus.Active,
                Mode = VKSessionMode.Continuous,
                TurnCount = 1,
                CreatedAt = now.AddHours(-1)
            });

            // Parent echoes
            db.Echoes.Add(new VKPsycheEchoEntity
            {
                TenantId = tenantId,
                Id = VKEchoId.New(GuidGenerator),
                SessionId = parentSessionId,
                Role = VKChatRole.User,
                Content = "Parent turn: My secret project is Project Chimera.",
                TokenCount = 15,
                CreatedAt = now.AddMinutes(-50)
            });

            db.Echoes.Add(new VKPsycheEchoEntity
            {
                TenantId = tenantId,
                Id = VKEchoId.New(GuidGenerator),
                SessionId = parentSessionId,
                Role = VKChatRole.Assistant,
                Content = "Parent turn acknowledged: Storing Project Chimera context.",
                TokenCount = 15,
                CreatedAt = now.AddMinutes(-49)
            });

            // Child session linked to parent via ParentSessionId
            db.Sessions.Add(new VKPsycheSessionEntity
            {
                TenantId = tenantId,
                Id = childSessionId,
                ParentSessionId = parentSessionId,
                Status = VKSessionStatus.Active,
                Mode = VKSessionMode.Continuous,
                TurnCount = 0,
                CreatedAt = now
            });

            await db.SaveChangesAsync();
        }

        ChatEngine.ClearBatches();

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "What project did I mention earlier?",
            SessionId = childSessionId,
            WeaveOnly = false
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        ChatEngine.ReceivedMessageBatches.Should().HaveCount(1);

        var sentMessages = ChatEngine.ReceivedMessageBatches[0];

        // Child pipeline execution must have inherited parent session's dialogue history
        sentMessages.Any(m => m.Content.Contains("Parent turn: My secret project is Project Chimera.")).Should().BeTrue();
        sentMessages.Any(m => m.Content.Contains("Parent turn acknowledged: Storing Project Chimera context.")).Should().BeTrue();
        sentMessages.Last().Content.Should().Be("What project did I mention earlier?");
    }

    [Fact]
    public async Task ExecuteAsync_NonExistentSessionId_ReturnsSessionNotFoundError()
    {
        // [DL.01] NotFound Boundary: Request with non-existent non-empty SessionId fails fast without invoking LLM
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var nonExistentSessionId = VKSessionId.New(GuidGenerator);

        ChatEngine.ClearBatches();

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Inquire against missing thread.",
            SessionId = nonExistentSessionId,
            WeaveOnly = false
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(VKPersistenceErrors.Repository.EntityNotFound);
        ChatEngine.ReceivedMessageBatches.Should().BeEmpty();
    }
}
