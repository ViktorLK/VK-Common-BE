namespace VK.Blocks.AI.Psyche.EFCore.UnitTests.Mapping;

/// <summary>
/// Unit tests for source-generated Entity &lt;-&gt; Domain mappers.
/// Validates bidirectional mapping accuracy and MapOnto in-place mutations.
/// Follows AP.01 and DL.01 rules.
/// </summary>
public sealed class PsycheEntityMappingTests : VKUnitTestBase
{
    [Fact]
    // [DL.01] Method_Scenario_Expected naming convention
    public void DirectiveMapper_ToDomainAndToEntity_RoundTripsAccurately()
    {
        // Arrange
        var entity = new VKPsycheDirectiveEntity
        {
            Id = new VKDirectiveId(Guid.NewGuid()),
            Name = "Master Compliance",
            Overview = "Overview description",
            BehaviorRules = "Rules of behavior",
            SafetyRules = "Safety boundaries",
            OutputConstraints = "Structured constraints",
            Priority = 2,
            TokenCount = 50
        };

        // Act
        var domain = entity.ToDomain();
        var entityBack = domain.ToEntity();

        // Assert
        domain.Id.Should().Be(entity.Id);
        domain.Name.Should().Be(entity.Name);
        domain.Overview.Should().Be(entity.Overview);
        domain.BehaviorRules.Should().Be(entity.BehaviorRules);
        domain.SafetyRules.Should().Be(entity.SafetyRules);
        domain.OutputConstraints.Should().Be(entity.OutputConstraints);
        domain.Priority.Should().Be(entity.Priority);
        domain.TokenCount.Should().Be(entity.TokenCount);

        entityBack.Id.Should().Be(entity.Id);
        entityBack.Name.Should().Be(entity.Name);
        entityBack.Overview.Should().Be(entity.Overview);
        entityBack.BehaviorRules.Should().Be(entity.BehaviorRules);
    }

    [Fact]
    public void DirectiveMapper_MapOnto_UpdatesTrackedEntityInPlace()
    {
        // Arrange
        var directiveId = new VKDirectiveId(Guid.NewGuid());
        var entity = new VKPsycheDirectiveEntity
        {
            Id = directiveId,
            Name = "Old Name",
            Overview = "Original",
            BehaviorRules = "Original rules",
            Priority = 1,
            TokenCount = 10
        };

        var updatedDomain = VKDirectiveCharter.Create(
            directiveId,
            "Updated Overview",
            "Updated rules",
            "Safety",
            "Constraints",
            5,
            25,
            name: "Updated Name").Value!;

        // Act
        updatedDomain.MapOnto(entity);

        // Assert
        entity.Name.Should().Be("Updated Name");
        entity.Overview.Should().Be("Updated Overview");
        entity.BehaviorRules.Should().Be("Updated rules");
        entity.Priority.Should().Be(5);
        entity.TokenCount.Should().Be(25);
    }

    [Fact]
    public void PatternMapper_ToDomainAndToEntity_FlattensAndRehydratesSegment()
    {
        // Arrange
        var entity = new VKPsychePatternEntity
        {
            Id = new VKPatternId(Guid.NewGuid()),
            Content = "Sample prompt pattern content",
            Name = "SamplePattern",
            TimelineDepth = 1,
            RelativeDepth = VKPromptRelativeDepth.BeforeDirective,
            DepthPriority = 10,
            TagName = "guidance",
            TokenCount = 20,
            Role = VKChatRole.Assistant
        };

        // Act
        var domain = entity.ToDomain();
        var entityBack = domain.ToEntity();

        // Assert
        domain.Id.Should().Be(entity.Id);
        domain.Payload.Content.Should().Be(entity.Content);
        domain.Name.Should().Be(entity.Name);
        domain.Coordinates.Role.Should().Be(VKChatRole.Assistant);
        domain.Coordinates.TimelineDepth.Should().Be(entity.TimelineDepth);
        domain.Coordinates.RelativeDepth.Should().Be(entity.RelativeDepth);
        domain.Coordinates.DepthPriority.Should().Be(entity.DepthPriority);
        domain.Coordinates.TagName.Should().Be(entity.TagName);
        domain.Payload.TokenCount.Should().Be(entity.TokenCount);

        entityBack.Id.Should().Be(entity.Id);
        entityBack.Content.Should().Be(entity.Content);
        entityBack.Role.Should().Be(VKChatRole.Assistant);
        entityBack.DepthPriority.Should().Be(entity.DepthPriority);
    }

    [Fact]
    public void PatternMapper_MapOnto_UpdatesTrackedEntityFields()
    {
        // Arrange
        var patternId = new VKPatternId(Guid.NewGuid());
        var entity = new VKPsychePatternEntity
        {
            Id = patternId,
            Content = "Old content",
            Name = "Old",
            DepthPriority = 1
        };

        var domain = VKPatternEntry.Create(
            patternId,
            new VKPromptCoordinates
            {
                DepthPriority = 9
            },
            new VKPromptPayload
            {
                Content = "New content",
                TokenCount = 5
            },
            name: "New").Value!;

        // Act
        domain.MapOnto(entity);

        // Assert
        entity.Content.Should().Be("New content");
        entity.Name.Should().Be("New");
        entity.DepthPriority.Should().Be(9);
    }

    [Fact]
    public void PersonaMapper_ToDomainAndToEntity_HandlesTraitsAndExtensions()
    {
        // Arrange
        var entity = new VKPsychePersonaEntity
        {
            Id = new VKPersonaId(Guid.NewGuid()),
            Name = "Tutor",
            Description = "Patient tutor persona",
            Traits = new Dictionary<string, string> { ["tone"] = "gentle" },
            Extensions = new Dictionary<string, object> { ["level"] = 5 },
            Priority = 1,
            TokenCount = 30
        };

        // Act
        var domain = entity.ToDomain();
        var entityBack = domain.ToEntity();

        // Assert
        domain.Id.Should().Be(entity.Id);
        domain.Name.Should().Be(entity.Name);
        domain.Description.Should().Be(entity.Description);
        domain.Traits.Should().ContainKey("tone").WhoseValue.Should().Be("gentle");

        entityBack.Id.Should().Be(entity.Id);
        entityBack.Name.Should().Be(entity.Name);
        entityBack.Traits.Should().ContainKey("tone");
    }

    [Fact]
    public void ProfileMapper_ToDomainAndToEntity_HandlesProfilePresenceCoordinatesAndSettings()
    {
        // Arrange
        var entity = new VKPsycheProfileEntity
        {
            Id = new VKProfileId(Guid.NewGuid()),
            DisplayName = "Jane Doe",
            PreferredLanguage = "en-US",
            Description = "User bio notes",
            AddressingTerm = "Ms. Doe",
            InteractionTone = VKInteractionTone.Professional,
            ResponseVerbosity = VKResponseVerbosity.Concise,
            EmojiPolicy = VKEmojiPolicy.None,
            DepthPriority = 10,
            TagName = "profile",
            TokenCount = 15
        };

        // Act
        var domain = entity.ToDomain();
        var entityBack = domain.ToEntity();

        // Assert
        domain.Id.Should().Be(entity.Id);
        domain.DisplayName.Should().Be(entity.DisplayName);
        domain.PreferredLanguage.Should().Be(entity.PreferredLanguage);
        domain.Description.Should().Be("User bio notes");
        domain.Coordinates.DepthPriority.Should().Be(10);
        domain.Coordinates.TagName.Should().Be("profile");
        domain.TokenCount.Should().Be(15);
        domain.AddressingTerm.Should().Be("Ms. Doe");
        domain.InteractionTone.Should().Be(VKInteractionTone.Professional);
        domain.ResponseVerbosity.Should().Be(VKResponseVerbosity.Concise);
        domain.EmojiPolicy.Should().Be(VKEmojiPolicy.None);

        entityBack.Id.Should().Be(entity.Id);
        entityBack.DisplayName.Should().Be(entity.DisplayName);
        entityBack.Description.Should().Be("User bio notes");
        entityBack.AddressingTerm.Should().Be("Ms. Doe");
    }

    [Fact]
    public void SessionMapper_ToDomainAndToEntity_HandlesSessionThreadState()
    {
        // Arrange
        var sessionId = new VKSessionId(Guid.NewGuid());
        var parentSessionId = new VKSessionId(Guid.NewGuid());
        var forkPointEchoId = new VKEchoId(Guid.NewGuid());
        var entity = new VKPsycheSessionEntity
        {
            Id = sessionId,
            Mode = VKSessionMode.Continuous,
            ParentSessionId = parentSessionId,
            ForkSourceSessionId = parentSessionId,
            ForkPointEchoId = forkPointEchoId,
            Status = VKSessionStatus.Active,
            TurnCount = 7,
            BaseTurnOffset = 10,
            IsSandbox = true,
            CreatedAt = DateTimeOffset.UtcNow
        };

        // Act
        var domain = entity.ToDomain();
        var entityBack = domain.ToEntity();

        // Assert
        domain.Id.Should().Be(sessionId);
        domain.Mode.Should().Be(VKSessionMode.Continuous);
        domain.ParentSessionId.Should().Be(parentSessionId);
        domain.ForkSourceSessionId.Should().Be(parentSessionId);
        domain.ForkPointEchoId.Should().Be(forkPointEchoId);
        domain.Status.Should().Be(VKSessionStatus.Active);
        domain.TurnCount.Should().Be(7);
        domain.BaseTurnOffset.Should().Be(10);
        domain.AbsoluteTurnCount.Should().Be(17);
        domain.IsSandbox.Should().BeTrue();

        entityBack.Id.Should().Be(sessionId);
        entityBack.ParentSessionId.Should().Be(parentSessionId);
        entityBack.ForkSourceSessionId.Should().Be(parentSessionId);
        entityBack.ForkPointEchoId.Should().Be(forkPointEchoId);
        entityBack.TurnCount.Should().Be(7);
        entityBack.BaseTurnOffset.Should().Be(10);
        entityBack.IsSandbox.Should().BeTrue();
    }

    [Fact]
    public void KnowledgeMapper_ToDomainAndToEntity_ProjectsChildKeys()
    {
        // Arrange
        var knowledgeId = new VKKnowledgeId(Guid.NewGuid());
        var entity = new VKPsycheKnowledgeEntity
        {
            Id = knowledgeId,
            Content = "Knowledge text content",
            Name = "CoreRule",
            TriggerType = VKKnowledgeTriggerType.Keyword,
            FilterLogic = VKKnowledgeFilterLogic.AndAll,
            DepthPriority = 3,
            TokenCount = 22,
            Keys = new List<VKPsycheKnowledgeKeyEntity>
            {
                new()
                {
                    KnowledgeId = knowledgeId,
                    Text = "core rule",
                    MatchType = VKKnowledgeMatchType.WholeWord,
                    CaseSensitive = false
                }
            }
        };

        // Act
        var domain = entity.ToDomain();
        var entityBack = domain.ToEntity();

        // Assert
        domain.Id.Should().Be(knowledgeId);
        domain.Payload.Content.Should().Be("Knowledge text content");
        domain.TriggerType.Should().Be(VKKnowledgeTriggerType.Keyword);
        domain.FilterLogic.Should().Be(VKKnowledgeFilterLogic.AndAll);
        domain.Keys.Should().ContainSingle();
        domain.Keys.First().Text.Should().Be("core rule");
        domain.Keys.First().MatchType.Should().Be(VKKnowledgeMatchType.WholeWord);

        entityBack.Id.Should().Be(knowledgeId);
        entityBack.Content.Should().Be("Knowledge text content");
        entityBack.Keys.Should().ContainSingle();
        entityBack.Keys.First().Text.Should().Be("core rule");
    }

    [Fact]
    public void KnowledgeKeyMapper_ToDomainAndToEntity_PreservesMatchingSettings()
    {
        // Arrange
        var entity = new VKPsycheKnowledgeKeyEntity
        {
            KnowledgeId = new VKKnowledgeId(Guid.NewGuid()),
            Text = "regex_pattern.*",
            MatchType = VKKnowledgeMatchType.Regex,
            CaseSensitive = true
        };

        // Act
        var domain = entity.ToDomain();
        var entityBack = domain.ToEntity();
        entityBack.KnowledgeId = entity.KnowledgeId;

        // Assert
        domain.Text.Should().Be("regex_pattern.*");
        domain.MatchType.Should().Be(VKKnowledgeMatchType.Regex);
        domain.CaseSensitive.Should().BeTrue();

        entityBack.KnowledgeId.Should().Be(entity.KnowledgeId);
        entityBack.Text.Should().Be("regex_pattern.*");
        entityBack.MatchType.Should().Be(VKKnowledgeMatchType.Regex);
        entityBack.CaseSensitive.Should().BeTrue();
    }
}
