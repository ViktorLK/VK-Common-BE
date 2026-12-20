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

namespace VK.Blocks.AI.Psyche.IntegrationTests.Knowledge;

/// <summary>
/// Integration tests verifying the end-to-end Knowledge feature slice:
/// loading from SQLite persistence, Native AOT Matcher execution, keyword lookback in Echo history,
/// and Tapestry XML wrapping in the woven prompt.
/// Follows AP.01 (sealed class default), CS.01, CS.03, and DL.01.
/// </summary>
public sealed class PsycheKnowledgeIntegrationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task ExecuteAsync_ConstantAndKeywordKnowledge_MatchesAndInjectsIntoPrompt()
    {
        // [DL.01] Happy Path: Constant knowledge is always injected, while Keyword knowledge matches user query
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var constantKnowledgeId = VKKnowledgeId.New(GuidGenerator);
        var keywordKnowledgeId = VKKnowledgeId.New(GuidGenerator);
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

            db.Knowledges.Add(new VKPsycheKnowledgeEntity
            {
                TenantId = tenantId,
                Id = constantKnowledgeId,
                Name = "ConstantArchPrinciple",
                Content = "Architectural Rule: Single responsibility and bounded context per aggregate.",
                TriggerType = VKKnowledgeTriggerType.Constant,
                Role = VKChatRole.System,
                DepthPriority = 1,
                IsEnabled = true,
                CreatedAt = now
            });

            var keywordEntity = new VKPsycheKnowledgeEntity
            {
                TenantId = tenantId,
                Id = keywordKnowledgeId,
                Name = "KubernetesDeployRule",
                Content = "Infrastructure Rule: Always specify readiness probes and memory limits for pods.",
                TriggerType = VKKnowledgeTriggerType.Keyword,
                Role = VKChatRole.System,
                DepthPriority = 2,
                IsEnabled = true,
                CreatedAt = now
            };

            keywordEntity.Keys.Add(new VKPsycheKnowledgeKeyEntity
            {
                KnowledgeId = keywordKnowledgeId,
                Text = "kubernetes",
                MatchType = VKKnowledgeMatchType.Contains,
                CaseSensitive = false
            });

            db.Knowledges.Add(keywordEntity);
            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "How should we deploy microservices to Kubernetes clusters?",
            SessionId = sessionId,
            KnowledgeIds = [constantKnowledgeId, keywordKnowledgeId],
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

        systemPrompt.Should().Contain("<knowledge>");
        systemPrompt.Should().Contain("Single responsibility and bounded context per aggregate.");
        systemPrompt.Should().Contain("Always specify readiness probes and memory limits for pods.");
    }

    [Fact]
    public async Task ExecuteAsync_WhenKeywordDoesNotMatch_ExcludesConditionalKnowledgeEntry()
    {
        // [DL.01] Negative Path: When keyword is absent in both user input and echo history, conditional entry is excluded
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var constantKnowledgeId = VKKnowledgeId.New(GuidGenerator);
        var keywordKnowledgeId = VKKnowledgeId.New(GuidGenerator);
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

            db.Knowledges.Add(new VKPsycheKnowledgeEntity
            {
                TenantId = tenantId,
                Id = constantKnowledgeId,
                Content = "Core Protocol: Data consistency over eventual availability.",
                TriggerType = VKKnowledgeTriggerType.Constant,
                Role = VKChatRole.System,
                DepthPriority = 1,
                IsEnabled = true,
                CreatedAt = now
            });

            var keywordEntity = new VKPsycheKnowledgeEntity
            {
                TenantId = tenantId,
                Id = keywordKnowledgeId,
                Content = "Kubernetes Security: Use ReadOnlyRootFilesystem.",
                TriggerType = VKKnowledgeTriggerType.Keyword,
                Role = VKChatRole.System,
                DepthPriority = 2,
                IsEnabled = true,
                CreatedAt = now
            };

            keywordEntity.Keys.Add(new VKPsycheKnowledgeKeyEntity
            {
                KnowledgeId = keywordKnowledgeId,
                Text = "kubernetes",
                MatchType = VKKnowledgeMatchType.Contains,
                CaseSensitive = false
            });

            db.Knowledges.Add(keywordEntity);
            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Can you explain the difference between optimistic and pessimistic locking?",
            SessionId = sessionId,
            KnowledgeIds = [constantKnowledgeId, keywordKnowledgeId],
            WeaveOnly = true
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var systemPrompt = string.Join("\n", result.Value!.Messages
            .Where(m => m.Role == VKChatRole.System)
            .Select(m => m.Content));

        // Constant entry must be present
        systemPrompt.Should().Contain("Data consistency over eventual availability.");
        // Unmatched keyword entry must NOT be present
        systemPrompt.Should().NotContain("ReadOnlyRootFilesystem");
    }

    [Fact]
    public async Task ExecuteAsync_KeywordAppearsInRecentEcho_TriggersKnowledgeViaScanDepth()
    {
        // [DL.01] History Lookback: Keyword absent from current UserInput is matched from recent historical Echo
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var keywordKnowledgeId = VKKnowledgeId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;

        await using (var db = CreateDbContext())
        {
            db.Sessions.Add(new VKPsycheSessionEntity
            {
                TenantId = tenantId,
                Id = sessionId,
                Status = VKSessionStatus.Active,
                TurnCount = 1,
                CreatedAt = now
            });

            // Seed historical dialogue turn containing the keyword
            db.Echoes.Add(new VKPsycheEchoEntity
            {
                TenantId = tenantId,
                Id = VKEchoId.New(GuidGenerator),
                SessionId = sessionId,
                Role = VKChatRole.User,
                Content = "Our production cluster runs on kubernetes version 1.30.",
                TokenCount = 15,
                CreatedAt = now.AddMinutes(-5)
            });

            db.Echoes.Add(new VKPsycheEchoEntity
            {
                TenantId = tenantId,
                Id = VKEchoId.New(GuidGenerator),
                SessionId = sessionId,
                Role = VKChatRole.Assistant,
                Content = "Understood, Kubernetes 1.30 has structured authorization configuration.",
                TokenCount = 15,
                CreatedAt = now.AddMinutes(-4)
            });

            var keywordEntity = new VKPsycheKnowledgeEntity
            {
                TenantId = tenantId,
                Id = keywordKnowledgeId,
                Content = "Cluster Policy: Ingress controllers must enforce mTLS encryption.",
                TriggerType = VKKnowledgeTriggerType.Keyword,
                Role = VKChatRole.System,
                DepthPriority = 1,
                IsEnabled = true,
                CreatedAt = now
            };

            keywordEntity.Keys.Add(new VKPsycheKnowledgeKeyEntity
            {
                KnowledgeId = keywordKnowledgeId,
                Text = "kubernetes",
                MatchType = VKKnowledgeMatchType.Contains,
                CaseSensitive = false
            });

            db.Knowledges.Add(keywordEntity);
            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        // Current user input does NOT contain the keyword "kubernetes"
        var request = new VKPsycheRequest
        {
            UserInput = "Please provide the recommended network policy for our setup.",
            SessionId = sessionId,
            KnowledgeIds = [keywordKnowledgeId],
            WeaveOnly = true
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert: Echo lookback scan detected "kubernetes" in the prior turn and activated the knowledge
        result.IsSuccess.Should().BeTrue();
        var systemPrompt = string.Join("\n", result.Value!.Messages
            .Where(m => m.Role == VKChatRole.System)
            .Select(m => m.Content));

        systemPrompt.Should().Contain("Ingress controllers must enforce mTLS encryption.");
    }
}
