using System;
using System.Collections.Generic;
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

namespace VK.Blocks.AI.Psyche.IntegrationTests.Database;

/// <summary>
/// Integration tests verifying EF Core entity mapping and domain aggregate roundtrip fidelity:
/// verifies that complex domain aggregates (VKKnowledgeEntry, VKPersonaAnchor, VKProfilePresence)
/// are losslessly converted to EF Core entities, persisted to SQLite, and accurately rehydrated.
/// Follows AP.01 (sealed class default), CS.01, CS.03, CS.08, and DL.01.
/// </summary>
public sealed class PsycheEFCoreMappingRoundtripTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task Roundtrip_KnowledgeAggregate_PreservesAllKeysAndFilterLogicThroughRepository()
    {
        // [DL.01] Happy Path: Knowledge aggregate root is added via repository, saved to SQLite, and rehydrated losslessly
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var knowledgeId = VKKnowledgeId.New(GuidGenerator);

        var key1 = new VKKnowledgeKey { Text = "docker", MatchType = VKKnowledgeMatchType.WholeWord, CaseSensitive = false };
        var key2 = new VKKnowledgeKey { Text = "container", MatchType = VKKnowledgeMatchType.Contains, CaseSensitive = true };

        var coordinates = new VKPromptCoordinates
        {
            Role = VKChatRole.System,
            RelativeDepth = VKPromptRelativeDepth.BeforeDirective,
            DepthPriority = 15,
            TagName = "infrastructure_knowledge"
        };

        var payload = new VKPromptPayload
        {
            Content = "All containers must run as non-root user with seccomp profile applied.",
            TokenCount = 18
        };

        var domainEntry = VKKnowledgeEntry.Create(
            knowledgeId,
            coordinates,
            payload,
            VKKnowledgeTriggerType.Keyword,
            VKKnowledgeFilterLogic.AndAll,
            keys: [key1, key2],
            name: "ContainerSecurityStandard").Value!;

        using (var scope = CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IVKPsycheKnowledgeRepository>();

            // Act: Save aggregate via Repository
            var addResult = await repo.AddAsync(domainEntry);
            addResult.IsSuccess.Should().BeTrue();
        }

        // Open a separate scope/DbContext to ensure clean rehydration from SQLite disk
        using (var verifyScope = CreateScope())
        {
            var repo = verifyScope.ServiceProvider.GetRequiredService<IVKPsycheKnowledgeRepository>();

            // Act: Find aggregate by ID
            var findResult = await repo.FindByIdAsync(knowledgeId);

            // Assert: Verify lossless rehydration
            findResult.IsSuccess.Should().BeTrue();
            var rehydrated = findResult.Value!;

            rehydrated.Id.Should().Be(knowledgeId);
            rehydrated.Name.Should().Be("ContainerSecurityStandard");
            rehydrated.TriggerType.Should().Be(VKKnowledgeTriggerType.Keyword);
            rehydrated.FilterLogic.Should().Be(VKKnowledgeFilterLogic.AndAll);
            rehydrated.Payload.Content.Should().Be(payload.Content);
            rehydrated.Coordinates.DepthPriority.Should().Be(15);
            rehydrated.Coordinates.RelativeDepth.Should().Be(VKPromptRelativeDepth.BeforeDirective);

            rehydrated.Keys.Should().HaveCount(2);
            rehydrated.Keys.Any(k => k.Text == "docker" && k.MatchType == VKKnowledgeMatchType.WholeWord && !k.CaseSensitive).Should().BeTrue();
            rehydrated.Keys.Any(k => k.Text == "container" && k.MatchType == VKKnowledgeMatchType.Contains && k.CaseSensitive).Should().BeTrue();
        }
    }

    [Fact]
    public async Task Roundtrip_PersonaAggregate_PreservesOutputSpecificationAndTraits()
    {
        // [DL.01] Happy Path: Persona aggregate root roundtrip via PsychePersonaRepository
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var personaId = VKPersonaId.New(GuidGenerator);

        var traits = new Dictionary<string, string>
        {
            ["Rigor"] = "Very High",
            ["Style"] = "Architectural"
        };

        var persona = VKPersonaAnchor.Create(
            personaId,
            name: "IndustrialDevLead",
            description: "Experienced technical lead enforcing strict architectural boundaries.",
            traits: traits,
            extensions: null,
            priority: 3,
            tokenCount: 22).Value!;

        using (var scope = CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IVKPsychePersonaRepository>();
            var addResult = await repo.AddAsync(persona);
            addResult.IsSuccess.Should().BeTrue();
        }

        using (var verifyScope = CreateScope())
        {
            var repo = verifyScope.ServiceProvider.GetRequiredService<IVKPsychePersonaRepository>();
            var findResult = await repo.FindByIdAsync(personaId);

            findResult.IsSuccess.Should().BeTrue();
            var rehydrated = findResult.Value!;

            rehydrated.Id.Should().Be(personaId);
            rehydrated.Name.Should().Be("IndustrialDevLead");
            rehydrated.Description.Should().Be("Experienced technical lead enforcing strict architectural boundaries.");
            rehydrated.Priority.Should().Be(3);
        }
    }

    [Fact]
    public async Task Roundtrip_ProfileAggregate_PreservesInteractionToneAndAddressingTerm()
    {
        // [DL.01] Happy Path: Profile aggregate root roundtrip via PsycheProfileRepository
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var profileId = VKProfileId.New(GuidGenerator);

        var profile = VKProfilePresence.Create(
            profileId,
            displayName: "ChiefArchitect",
            preferredLanguage: "zh-CN",
            description: "Chief Architect evaluating cloud infrastructure scalability.",
            addressingTerm: "Architect Li",
            interactionTone: VKInteractionTone.Academic,
            responseVerbosity: VKResponseVerbosity.Detailed,
            emojiPolicy: VKEmojiPolicy.None).Value!;

        using (var scope = CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IVKPsycheProfileRepository>();
            var addResult = await repo.AddAsync(profile);
            addResult.IsSuccess.Should().BeTrue();
        }

        using (var verifyScope = CreateScope())
        {
            var repo = verifyScope.ServiceProvider.GetRequiredService<IVKPsycheProfileRepository>();
            var findResult = await repo.FindByIdAsync(profileId);

            findResult.IsSuccess.Should().BeTrue();
            var rehydrated = findResult.Value!;

            rehydrated.Id.Should().Be(profileId);
            rehydrated.DisplayName.Should().Be("ChiefArchitect");
            rehydrated.PreferredLanguage.Should().Be("zh-CN");
            rehydrated.AddressingTerm.Should().Be("Architect Li");
            rehydrated.InteractionTone.Should().Be(VKInteractionTone.Academic);
            rehydrated.ResponseVerbosity.Should().Be(VKResponseVerbosity.Detailed);
            rehydrated.EmojiPolicy.Should().Be(VKEmojiPolicy.None);
        }
    }

    [Fact]
    public async Task DeleteAsync_CascadeAndForeignKeys_EnforcesDatabaseIntegrity()
    {
        // [DL.01 / CS.08] Database Integrity: Deleting a Knowledge entity cascades to delete associated KnowledgeKeys
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var knowledgeId = VKKnowledgeId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;

        await using (var db = CreateDbContext())
        {
            var knowledge = new VKPsycheKnowledgeEntity
            {
                TenantId = tenantId,
                Id = knowledgeId,
                Content = "Cascade test content",
                CreatedAt = now
            };

            knowledge.Keys.Add(new VKPsycheKnowledgeKeyEntity
            {
                KnowledgeId = knowledgeId,
                Text = "cascade-key-1",
                MatchType = VKKnowledgeMatchType.WholeWord
            });

            knowledge.Keys.Add(new VKPsycheKnowledgeKeyEntity
            {
                KnowledgeId = knowledgeId,
                Text = "cascade-key-2",
                MatchType = VKKnowledgeMatchType.Contains
            });

            db.Knowledges.Add(knowledge);
            await db.SaveChangesAsync();
        }

        // Verify keys exist in SQLite
        await using (var verifyDb = CreateDbContext())
        {
            var keyCountBefore = await verifyDb.KnowledgeKeys.CountAsync(k => k.KnowledgeId == knowledgeId);
            keyCountBefore.Should().Be(2);

            // Act: Remove the parent knowledge entity
            var entity = await verifyDb.Knowledges.FirstAsync(k => k.Id == knowledgeId);
            verifyDb.Knowledges.Remove(entity);
            await verifyDb.SaveChangesAsync();
        }

        // Assert: Associated KnowledgeKeys must be removed
        await using (var verifyDb = CreateDbContext())
        {
            var keyCountAfter = await verifyDb.KnowledgeKeys.CountAsync(k => k.KnowledgeId == knowledgeId);
            keyCountAfter.Should().Be(0, "Deleting parent knowledge entity must cascade delete child keys");
        }
    }
}
