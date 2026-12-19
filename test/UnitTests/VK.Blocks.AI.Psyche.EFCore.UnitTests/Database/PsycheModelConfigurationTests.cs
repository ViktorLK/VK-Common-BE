using Microsoft.EntityFrameworkCore;
using VK.Blocks.AI.Psyche.EFCore.UnitTests.Fixtures;
using VK.Blocks.Core;
using VK.Blocks.Testing.EntityFramework;
using VK.Blocks.Testing.EntityFramework.Sqlite;

namespace VK.Blocks.AI.Psyche.EFCore.UnitTests.Database;

/// <summary>
/// Contract and ModelBuilder integration tests for AI.Psyche.EFCore entity configurations.
/// Uses <see cref="VKEfCoreFixture{TDbContext}"/> with SQLite in-memory.
/// Validates CS.08 rules (table names, primary keys, composite keys, constraints).
/// </summary>
public sealed class PsycheModelConfigurationTests : VKUnitTestBase, IAsyncLifetime
{
    private readonly VKEfCoreFixture<TestPsycheDbContext> _fixture;
    private TestPsycheDbContext _dbContext = null!;

    public PsycheModelConfigurationTests()
    {
#pragma warning disable CA2000 // Ownership of VKSqliteDatabaseProvider is transferred to and managed by VKEfCoreFixture
        _fixture = new VKEfCoreFixture<TestPsycheDbContext>(new VKSqliteDatabaseProvider());
#pragma warning restore CA2000
    }

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _dbContext = _fixture.CreateDbContext();
    }

    public async Task DisposeAsync()
    {
        if (_dbContext is not null)
        {
            await _dbContext.DisposeAsync();
        }
        await _fixture.DisposeAsync();
    }

    [Fact]
    // [DL.01] Method_Scenario_Expected naming convention
    public void ModelBuilder_WhenEntitiesConfigured_RegistersStandardTableNames()
    {
        // Act
        var model = _dbContext.Model;

        // Assert
        model.FindEntityType(typeof(VKPsycheEchoEntity))!.GetTableName().Should().Be("VK_AI_Psyche_Echo");
        model.FindEntityType(typeof(VKPsycheDirectiveEntity))!.GetTableName().Should().Be("VK_AI_Psyche_Directive");
        model.FindEntityType(typeof(VKPsycheKnowledgeEntity))!.GetTableName().Should().Be("VK_AI_Psyche_Knowledge");
        model.FindEntityType(typeof(VKPsycheKnowledgeKeyEntity))!.GetTableName().Should().Be("VK_AI_Psyche_Knowledge_Key");
        model.FindEntityType(typeof(VKPsychePatternEntity))!.GetTableName().Should().Be("VK_AI_Psyche_Pattern");
        model.FindEntityType(typeof(VKPsychePersonaEntity))!.GetTableName().Should().Be("VK_AI_Psyche_Persona");
        model.FindEntityType(typeof(VKPsycheProfileEntity))!.GetTableName().Should().Be("VK_AI_Psyche_Profile");
        model.FindEntityType(typeof(VKPsycheSessionEntity))!.GetTableName().Should().Be("VK_AI_Psyche_Session");
    }

    [Fact]
    public void ModelBuilder_KnowledgeKeyEntity_HasCompositePrimaryKey()
    {
        // Act
        var keyEntity = _dbContext.Model.FindEntityType(typeof(VKPsycheKnowledgeKeyEntity))!;
        var primaryKey = keyEntity.FindPrimaryKey()!;

        // Assert
        primaryKey.Properties.Select(p => p.Name).Should().BeEquivalentTo([nameof(VKPsycheKnowledgeKeyEntity.KnowledgeId), nameof(VKPsycheKnowledgeKeyEntity.Text)]);
    }

    [Fact]
    public async Task Database_KnowledgeAndKeys_SupportsCrudRoundTrip()
    {
        // Arrange
        var knowledgeId = new VKKnowledgeId(Guid.NewGuid());
        var knowledge = new VKPsycheKnowledgeEntity
        {
            Id = knowledgeId,
            Content = "Vector Architecture Guide",
            Name = "Architecture",
            DepthPriority = 10,
            CreatedAt = DateTimeOffset.UtcNow
        };

        var key1 = new VKPsycheKnowledgeKeyEntity
        {
            KnowledgeId = knowledgeId,
            Text = "vector architecture",
            MatchType = VKKnowledgeMatchType.Contains
        };

        var key2 = new VKPsycheKnowledgeKeyEntity
        {
            KnowledgeId = knowledgeId,
            Text = "guide",
            MatchType = VKKnowledgeMatchType.WholeWord
        };

        _dbContext.Knowledges.Add(knowledge);
        _dbContext.KnowledgeKeys.AddRange(key1, key2);
        await _dbContext.SaveChangesAsync();

        // Act - Query back via new context
        using var queryContext = _fixture.CreateDbContext();
        var retrievedKnowledge = await queryContext.Knowledges.FindAsync(knowledgeId);
        var retrievedKeys = await queryContext.KnowledgeKeys
            .Where(k => k.KnowledgeId == knowledgeId)
            .OrderBy(k => k.Text)
            .ToListAsync();

        // Assert
        retrievedKnowledge.Should().NotBeNull();
        retrievedKnowledge!.Content.Should().Be("Vector Architecture Guide");
        retrievedKeys.Should().HaveCount(2);
        retrievedKeys[0].Text.Should().Be("guide");
        retrievedKeys[1].Text.Should().Be("vector architecture");
    }

    [Fact]
    public async Task Database_EchoEntity_SupportsCrudRoundTrip()
    {
        // Arrange
        var echoId = new VKEchoId(Guid.NewGuid());
        var sessionId = new VKSessionId(Guid.NewGuid());
        var echo = new VKPsycheEchoEntity
        {
            Id = echoId,
            SessionId = sessionId,
            Role = VKChatRole.User,
            Content = "Hello assistant",
            TokenCount = 5,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _dbContext.Echoes.Add(echo);
        await _dbContext.SaveChangesAsync();

        // Act
        using var queryContext = _fixture.CreateDbContext();
        var retrieved = await queryContext.Echoes.FindAsync(echoId);

        // Assert
        retrieved.Should().NotBeNull();
        retrieved!.SessionId.Should().Be(sessionId);
        retrieved.Role.Should().Be(VKChatRole.User);
        retrieved.Content.Should().Be("Hello assistant");
    }

    [Fact]
    public async Task Database_DirectiveEntity_SupportsCrudRoundTrip()
    {
        // Arrange
        var directiveId = new VKDirectiveId(Guid.NewGuid());
        var directive = new VKPsycheDirectiveEntity
        {
            Id = directiveId,
            Name = "Master Directive",
            BehaviorRules = "Strict compliance",
            SafetyRules = "No sensitive data leaks",
            OutputConstraints = "JSON format",
            Overview = "Master Directive",
            Priority = 1,
            TokenCount = 45,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _dbContext.Directives.Add(directive);
        await _dbContext.SaveChangesAsync();

        // Act
        using var queryContext = _fixture.CreateDbContext();
        var retrieved = await queryContext.Directives.FindAsync(directiveId);

        // Assert
        retrieved.Should().NotBeNull();
        retrieved!.Name.Should().Be("Master Directive");
        retrieved.BehaviorRules.Should().Be("Strict compliance");
        retrieved.SafetyRules.Should().Be("No sensitive data leaks");
        retrieved.TokenCount.Should().Be(45);
    }

    [Fact]
    public async Task Database_PatternEntity_SupportsCrudRoundTrip()
    {
        // Arrange
        var patternId = new VKPatternId(Guid.NewGuid());
        var pattern = new VKPsychePatternEntity
        {
            Id = patternId,
            Content = "Q: {query}\nA: {response}",
            Name = "QA Pattern",
            DepthPriority = 5,
            TokenCount = 15,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _dbContext.Patterns.Add(pattern);
        await _dbContext.SaveChangesAsync();

        // Act
        using var queryContext = _fixture.CreateDbContext();
        var retrieved = await queryContext.Patterns.FindAsync(patternId);

        // Assert
        retrieved.Should().NotBeNull();
        retrieved!.Name.Should().Be("QA Pattern");
        retrieved.Content.Should().Be("Q: {query}\nA: {response}");
        retrieved.Role.Should().Be(VKChatRole.System);
    }

    [Fact]
    public async Task Database_PersonaEntity_SupportsCrudRoundTrip()
    {
        // Arrange
        var personaId = new VKPersonaId(Guid.NewGuid());
        var persona = new VKPsychePersonaEntity
        {
            Id = personaId,
            Name = "TechnicalArchitect",
            Description = "Senior Cloud Architect",
            Traits = new System.Collections.Generic.Dictionary<string, string>
            {
                ["detail_level"] = "deep",
                ["code_style"] = "idiomatic"
            },
            Priority = 3,
            TokenCount = 35,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _dbContext.Personas.Add(persona);
        await _dbContext.SaveChangesAsync();

        // Act
        using var queryContext = _fixture.CreateDbContext();
        var retrieved = await queryContext.Personas.FindAsync(personaId);

        // Assert
        retrieved.Should().NotBeNull();
        retrieved!.Name.Should().Be("TechnicalArchitect");
        retrieved.Traits.Should().ContainKey("detail_level").WhoseValue.Should().Be("deep");
        retrieved.Traits.Should().ContainKey("code_style").WhoseValue.Should().Be("idiomatic");
    }

    [Fact]
    public async Task Database_ProfileEntity_SupportsCrudRoundTrip()
    {
        // Arrange
        var profileId = new VKProfileId(Guid.NewGuid());
        var profile = new VKPsycheProfileEntity
        {
            Id = profileId,
            DisplayName = "Test User",
            PreferredLanguage = "ja-JP",
            Description = "Test bio instructions",
            DepthPriority = 10,
            TagName = "profile",
            TokenCount = 20,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _dbContext.Profiles.Add(profile);
        await _dbContext.SaveChangesAsync();

        // Act
        using var queryContext = _fixture.CreateDbContext();
        var retrieved = await queryContext.Profiles.FindAsync(profileId);

        // Assert
        retrieved.Should().NotBeNull();
        retrieved!.DisplayName.Should().Be("Test User");
        retrieved.PreferredLanguage.Should().Be("ja-JP");
        retrieved.Description.Should().Be("Test bio instructions");
    }

    [Fact]
    public async Task Database_SessionEntity_SupportsCrudRoundTrip()
    {
        // Arrange
        var sessionId = new VKSessionId(Guid.NewGuid());
        var session = new VKPsycheSessionEntity
        {
            Id = sessionId,
            Mode = VKSessionMode.Isolated,
            Status = VKSessionStatus.Active,
            TurnCount = 5,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _dbContext.Sessions.Add(session);
        await _dbContext.SaveChangesAsync();

        // Act
        using var queryContext = _fixture.CreateDbContext();
        var retrieved = await queryContext.Sessions.FindAsync(sessionId);

        // Assert
        retrieved.Should().NotBeNull();
        retrieved!.TurnCount.Should().Be(5);
        retrieved.Mode.Should().Be(VKSessionMode.Isolated);
        retrieved.Status.Should().Be(VKSessionStatus.Active);
    }
}
