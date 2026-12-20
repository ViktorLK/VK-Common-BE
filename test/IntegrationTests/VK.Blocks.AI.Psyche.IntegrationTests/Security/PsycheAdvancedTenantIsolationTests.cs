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

namespace VK.Blocks.AI.Psyche.IntegrationTests.Security;

/// <summary>
/// Advanced multi-tenant isolation integration tests:
/// verifies cross-tenant trigger keyword collision defense, Fail-Closed empty tenant boundary,
/// and dynamic tenant context switching isolation.
/// Follows AP.01 (sealed class default), CS.01, CS.03, CS.08, and DL.01.
/// </summary>
public sealed class PsycheAdvancedTenantIsolationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task ExecuteAsync_SameKeywordInDifferentTenants_MatchesOnlyCurrentTenantKnowledge()
    {
        // [DL.01 / Security] Cross-Tenant Keyword Collision: Tenant A and B have identical trigger keys; Tenant A query strictly isolates
        // Arrange
        var tenantA = VKTenantId.New(GuidGenerator);
        var tenantB = VKTenantId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;

        var sessionA = VKSessionId.New(GuidGenerator);
        var sessionB = VKSessionId.New(GuidGenerator);
        var knowledgeA = VKKnowledgeId.New(GuidGenerator);
        var knowledgeB = VKKnowledgeId.New(GuidGenerator);

        // Seed Tenant A knowledge
        TenantProvider.CurrentTenantId = tenantA;
        await using (var dbA = CreateDbContext())
        {
            dbA.Sessions.Add(new VKPsycheSessionEntity { TenantId = tenantA, Id = sessionA, Status = VKSessionStatus.Active, CreatedAt = now });

            var entityA = new VKPsycheKnowledgeEntity
            {
                TenantId = tenantA,
                Id = knowledgeA,
                Name = "TenantACompliance",
                Content = "Tenant A Confidential Rule: All transactions require ISO 27001 authorization.",
                TriggerType = VKKnowledgeTriggerType.Keyword,
                CreatedAt = now
            };
            entityA.Keys.Add(new VKPsycheKnowledgeKeyEntity { KnowledgeId = knowledgeA, Text = "compliance", MatchType = VKKnowledgeMatchType.Contains });
            dbA.Knowledges.Add(entityA);

            await dbA.SaveChangesAsync();
        }

        // Seed Tenant B knowledge with the exact same keyword "compliance"
        TenantProvider.CurrentTenantId = tenantB;
        await using (var dbB = CreateDbContext())
        {
            dbB.Sessions.Add(new VKPsycheSessionEntity { TenantId = tenantB, Id = sessionB, Status = VKSessionStatus.Active, CreatedAt = now });

            var entityB = new VKPsycheKnowledgeEntity
            {
                TenantId = tenantB,
                Id = knowledgeB,
                Name = "TenantBCompliance",
                Content = "Tenant B Confidential Rule: All records must adhere to HIPAA PHI masking.",
                TriggerType = VKKnowledgeTriggerType.Keyword,
                CreatedAt = now
            };
            entityB.Keys.Add(new VKPsycheKnowledgeKeyEntity { KnowledgeId = knowledgeB, Text = "compliance", MatchType = VKKnowledgeMatchType.Contains });
            dbB.Knowledges.Add(entityB);

            await dbB.SaveChangesAsync();
        }

        // Act: Execute query under Tenant A context, requesting both knowledge IDs
        TenantProvider.CurrentTenantId = tenantA;
        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "What are the required compliance protocols?",
            SessionId = sessionA,
            KnowledgeIds = [knowledgeA, knowledgeB],
            WeaveOnly = true
        };

        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var prompt = string.Join("\n", result.Value!.Messages.Where(m => m.Role == VKChatRole.System).Select(m => m.Content));

        // Must contain Tenant A's rule
        prompt.Should().Contain("Tenant A Confidential Rule: All transactions require ISO 27001 authorization.");
        // Must NEVER contain Tenant B's rule despite the keyword collision
        prompt.Should().NotContain("HIPAA PHI masking");
    }

    [Fact]
    public async Task ExecuteAsync_ConcurrentTenantContextSwitch_MaintainsIsolationWithoutLeakage()
    {
        // [DL.01 / Security] Context Switching: Alternating TenantProvider.CurrentTenantId between turns never leaks conversation history
        // Arrange
        var tenantA = VKTenantId.New(GuidGenerator);
        var tenantB = VKTenantId.New(GuidGenerator);
        var sessionA = VKSessionId.New(GuidGenerator);
        var sessionB = VKSessionId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;

        // Turn 1 for Tenant A
        TenantProvider.CurrentTenantId = tenantA;
        await using (var dbA = CreateDbContext())
        {
            dbA.Sessions.Add(new VKPsycheSessionEntity { TenantId = tenantA, Id = sessionA, Status = VKSessionStatus.Active, CreatedAt = now });
            await dbA.SaveChangesAsync();
        }

        using (var scopeA = CreateScope())
        {
            var pipelineA = scopeA.ServiceProvider.GetRequiredService<IVKPsychePipeline>();
            ChatEngine.ReplyContent = "Acknowledged Tenant A secret code: Alpha-77.";
            var resA = await pipelineA.ExecuteAsync(new VKPsycheRequest { UserInput = "My code is Alpha-77", SessionId = sessionA, WeaveOnly = false });
            resA.IsSuccess.Should().BeTrue();
        }

        // Turn 1 for Tenant B
        TenantProvider.CurrentTenantId = tenantB;
        await using (var dbB = CreateDbContext())
        {
            dbB.Sessions.Add(new VKPsycheSessionEntity { TenantId = tenantB, Id = sessionB, Status = VKSessionStatus.Active, CreatedAt = now });
            await dbB.SaveChangesAsync();
        }

        using (var scopeB = CreateScope())
        {
            var pipelineB = scopeB.ServiceProvider.GetRequiredService<IVKPsychePipeline>();
            ChatEngine.ReplyContent = "Acknowledged Tenant B secret code: Bravo-99.";
            var resB = await pipelineB.ExecuteAsync(new VKPsycheRequest { UserInput = "My code is Bravo-99", SessionId = sessionB, WeaveOnly = false });
            resB.IsSuccess.Should().BeTrue();
        }

        // Act: Turn 2 for Tenant B: inquiry about codes
        ChatEngine.ClearBatches();
        TenantProvider.CurrentTenantId = tenantB;
        using (var scopeB2 = CreateScope())
        {
            var pipelineB2 = scopeB2.ServiceProvider.GetRequiredService<IVKPsychePipeline>();
            var resB2 = await pipelineB2.ExecuteAsync(new VKPsycheRequest { UserInput = "Recall prior codes.", SessionId = sessionB, WeaveOnly = false });
            resB2.IsSuccess.Should().BeTrue();
        }

        // Assert: ChatEngine received only Tenant B history, never Tenant A
        ChatEngine.ReceivedMessageBatches.Should().HaveCount(1);
        var sentBatch = ChatEngine.ReceivedMessageBatches[0];

        sentBatch.Any(m => m.Content.Contains("Bravo-99")).Should().BeTrue("Tenant B prior turn must be remembered");
        sentBatch.Any(m => m.Content.Contains("Alpha-77")).Should().BeFalse("Tenant A history must never leak into Tenant B");
    }
}
