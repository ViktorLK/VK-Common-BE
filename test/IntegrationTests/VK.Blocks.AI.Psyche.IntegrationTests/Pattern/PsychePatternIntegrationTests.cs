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

namespace VK.Blocks.AI.Psyche.IntegrationTests.Pattern;

/// <summary>
/// Integration tests verifying the Pattern (Few-Shot examples/templates) feature slice:
/// loading from SQLite persistence, dual-factor deterministic sorting (DepthPriority ascending,
/// then request declaration order), and Tapestry prompt injection.
/// Follows AP.01 (sealed class default), CS.01, CS.03, and DL.01.
/// </summary>
public sealed class PsychePatternIntegrationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task ExecuteAsync_MultiplePatterns_EnforcesDepthPriorityAndDeclarationOrder()
    {
        // [DL.01] Happy Path: Multiple patterns are deterministically sorted by DepthPriority (asc) and request order tie-breaking
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var patternId1 = VKPatternId.New(GuidGenerator);
        var patternId2 = VKPatternId.New(GuidGenerator);
        var patternId3 = VKPatternId.New(GuidGenerator);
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

            // Pattern 1: DepthPriority = 20 (Should appear last)
            db.Patterns.Add(new VKPsychePatternEntity
            {
                TenantId = tenantId,
                Id = patternId1,
                Name = "LatePattern",
                Content = "--- PATTERN_LATE: High priority number appears after lower numbers ---",
                Role = VKChatRole.System,
                DepthPriority = 20,
                CreatedAt = now
            });

            // Pattern 2: DepthPriority = 5, declared second in request
            db.Patterns.Add(new VKPsychePatternEntity
            {
                TenantId = tenantId,
                Id = patternId2,
                Name = "EarlyPatternBeta",
                Content = "--- PATTERN_EARLY_BETA: Depth 5 declared second ---",
                Role = VKChatRole.System,
                DepthPriority = 5,
                CreatedAt = now
            });

            // Pattern 3: DepthPriority = 5, declared first in request
            db.Patterns.Add(new VKPsychePatternEntity
            {
                TenantId = tenantId,
                Id = patternId3,
                Name = "EarlyPatternAlpha",
                Content = "--- PATTERN_EARLY_ALPHA: Depth 5 declared first ---",
                Role = VKChatRole.System,
                DepthPriority = 5,
                CreatedAt = now
            });

            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        // Request declares: [patternId1 (depth 20), patternId3 (depth 5), patternId2 (depth 5)]
        var request = new VKPsycheRequest
        {
            UserInput = "Format the output according to the patterns.",
            SessionId = sessionId,
            PatternIds = [patternId1, patternId3, patternId2],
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

        var alphaIdx = systemPrompt.IndexOf("PATTERN_EARLY_ALPHA", StringComparison.Ordinal);
        var betaIdx = systemPrompt.IndexOf("PATTERN_EARLY_BETA", StringComparison.Ordinal);
        var lateIdx = systemPrompt.IndexOf("PATTERN_LATE", StringComparison.Ordinal);

        // All 3 patterns must be rendered
        alphaIdx.Should().BeGreaterThanOrEqualTo(0);
        betaIdx.Should().BeGreaterThan(alphaIdx, "Alpha was declared before Beta at the same DepthPriority 5");
        lateIdx.Should().BeGreaterThan(betaIdx, "LatePattern has DepthPriority 20 and must follow DepthPriority 5");
    }
}
