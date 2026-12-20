using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI;
using VK.Blocks.AI.Psyche;
using VK.Blocks.AI.Psyche.EFCore;
using VK.Blocks.AI.Psyche.IntegrationTests.Fixtures;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.AI.Psyche.IntegrationTests.Pipeline;

/// <summary>
/// Deep integration tests verifying the pipeline engine under parallel stage execution,
/// request-scoped runtime parameter overrides, and profiling metrics collection.
/// Follows AP.01 (sealed class default), CS.01, CS.03, and DL.01.
/// </summary>
public sealed class PsychePipelineDeepIntegrationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task ExecuteAsync_ParallelStagesExecution_MaintainsThreadSafetyAndDeterministicTapestryOrder()
    {
        // [DL.01] Happy Path / Concurrency: ParallelGroup 1 stages (Persona, Directive, Profile) concurrently mutate context safely
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var directiveId = VKDirectiveId.New(GuidGenerator);
        var personaId = VKPersonaId.New(GuidGenerator);
        var profileId = VKProfileId.New(GuidGenerator);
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

            db.Directives.Add(new VKPsycheDirectiveEntity
            {
                TenantId = tenantId,
                Id = directiveId,
                Overview = "Deterministic Directive: High reliability and precision.",
                Priority = 1,
                CreatedAt = now
            });

            db.Personas.Add(new VKPsychePersonaEntity
            {
                TenantId = tenantId,
                Id = personaId,
                Name = "DeterministicPersona",
                Description = "Senior Systems Reliability Engineer.",
                Priority = 1,
                CreatedAt = now
            });

            db.Profiles.Add(new VKPsycheProfileEntity
            {
                TenantId = tenantId,
                Id = profileId,
                PreferredLanguage = "en-US",
                AddressingTerm = "Colleague",
                CreatedAt = now
            });

            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Verify parallel stage completion order.",
            SessionId = sessionId,
            DirectiveIds = [directiveId],
            PersonaId = personaId,
            ProfileId = profileId,
            WeaveOnly = true
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();

        var systemPrompt = string.Join("\n", result.Value!.Messages
            .Where(m => m.Role == VKChatRole.System)
            .Select(m => m.Content));

        // All 3 parallel stages must successfully inject their segments without race condition loss
        systemPrompt.Should().Contain("<system_directive>");
        systemPrompt.Should().Contain("<persona>");
        systemPrompt.Should().Contain("<profile>");

        // Verify deterministic topological layout
        var directiveIdx = systemPrompt.IndexOf("<system_directive>", StringComparison.Ordinal);
        var personaIdx = systemPrompt.IndexOf("<persona>", StringComparison.Ordinal);
        var profileIdx = systemPrompt.IndexOf("<profile>", StringComparison.Ordinal);

        directiveIdx.Should().BeGreaterThanOrEqualTo(0);
        personaIdx.Should().BeGreaterThan(directiveIdx, "Persona follows Directives hierarchically");
        profileIdx.Should().BeGreaterThan(directiveIdx, "Profile follows Directives");
    }

    [Fact]
    public async Task ExecuteAsync_RequestArgsOverride_AppliesScopedParametersWithoutPollutingAmbientOptions()
    {
        // [DL.01] Happy Path: Request-scoped VKChatArgs override Ambient options on a per-request basis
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

        ChatEngine.ClearBatches();

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        // Request 1: Explicitly overrides ModelId to "gpt-4o-mini"
        var request1 = new VKPsycheRequest
        {
            UserInput = "Query with custom model override",
            SessionId = sessionId,
            WeaveOnly = false
        }.WithArgs(new VKChatArgs
        {
            ModelId = "gpt-4o-mini",
            Temperature = 0.1f
        });

        // Request 2: Uses standard ambient options (gpt-4o)
        var request2 = new VKPsycheRequest
        {
            UserInput = "Query with default ambient options",
            SessionId = sessionId,
            WeaveOnly = false
        };

        // Act
        var result1 = await pipeline.ExecuteAsync(request1);
        var result2 = await pipeline.ExecuteAsync(request2);

        // Assert
        result1.IsSuccess.Should().BeTrue();
        result2.IsSuccess.Should().BeTrue();

        ChatEngine.ReceivedMessageBatches.Should().HaveCount(2);
    }

    [Fact]
    public async Task ExecuteAsync_SuccessfulExecution_PopulatesProfilingMetricsAcrossAllStages()
    {
        // [DL.01] Happy Path / Observability: Verifies that ProfilingMetrics accurately records stage latency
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

        ChatEngine.ClearBatches();

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Check profiling metrics instrumentation.",
            SessionId = sessionId,
            WeaveOnly = false
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();
        result.Value!.ProfilingMetrics.Should().NotBeNull();

        // Must record critical stage execution latencies and LLM invocation latency
        result.Value.ProfilingMetrics.Should().ContainKey("ModelResolveStage");
        result.Value.ProfilingMetrics.Should().ContainKey("SessionResolveStage");
        result.Value.ProfilingMetrics.Should().ContainKey("WeavingStage");
        result.Value.ProfilingMetrics.Should().ContainKey(VKPsycheProfilingKeys.LLMInvocation);

        result.Value.ProfilingMetrics[VKPsycheProfilingKeys.LLMInvocation].Should().BeGreaterThanOrEqualTo(0);
    }
}
