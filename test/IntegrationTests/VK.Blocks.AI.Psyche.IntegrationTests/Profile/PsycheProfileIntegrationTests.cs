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
using VK.Blocks.Persistence;
using Xunit;

namespace VK.Blocks.AI.Psyche.IntegrationTests.Profile;

/// <summary>
/// Integration tests verifying the User Profile feature slice:
/// loading user presence and preferences from SQLite persistence, rendering structured XML tags,
/// relative positioning after directives, and missing entity error handling.
/// Follows AP.01 (sealed class default), CS.01, CS.03, and DL.01.
/// </summary>
public sealed class PsycheProfileIntegrationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task ExecuteAsync_WithProfileId_RendersProfileSegmentAfterDirective()
    {
        // [DL.01] Happy Path: Profile is resolved from SQLite, formatted as <user_profile>, and positioned topologically after Directives
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var directiveId = VKDirectiveId.New(GuidGenerator);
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
                Overview = "Primary Directive: Provide concise, security-first recommendations.",
                Priority = 1,
                CreatedAt = now
            });

            db.Profiles.Add(new VKPsycheProfileEntity
            {
                TenantId = tenantId,
                Id = profileId,
                DisplayName = "Developer Taro",
                PreferredLanguage = "ja-JP",
                AddressingTerm = "Taro-san",
                InteractionTone = VKInteractionTone.Friendly,
                ResponseVerbosity = VKResponseVerbosity.Concise,
                Description = "Senior Cloud Native Engineer interested in eBPF and Rust.",
                CreatedAt = now
            });

            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "What are the key benefits of eBPF observability?",
            SessionId = sessionId,
            DirectiveIds = [directiveId],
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

        // Verify XML Tags and contents
        systemPrompt.Should().Contain("<system_directive>");
        systemPrompt.Should().Contain("<profile>");
        systemPrompt.Should().Contain("<output_language>ja-JP</output_language>");
        systemPrompt.Should().Contain("Taro-san");

        // Verify Topologic Positioning: Directives must appear before Profile
        var directiveIdx = systemPrompt.IndexOf("<system_directive>", StringComparison.Ordinal);
        var profileIdx = systemPrompt.IndexOf("<profile>", StringComparison.Ordinal);

        directiveIdx.Should().BeGreaterThanOrEqualTo(0);
        profileIdx.Should().BeGreaterThan(directiveIdx);
    }

    [Fact]
    public async Task ExecuteAsync_WithNonExistentProfileId_ReturnsEntityNotFoundError()
    {
        // [DL.01] NotFound Boundary: Passing an unpersisted ProfileId fails fast with Repository.EntityNotFound
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var nonExistentProfileId = VKProfileId.New(GuidGenerator);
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
            UserInput = "Brief me on system status.",
            SessionId = sessionId,
            ProfileId = nonExistentProfileId,
            WeaveOnly = true
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(VKPersistenceErrors.Repository.EntityNotFound);
    }
}
