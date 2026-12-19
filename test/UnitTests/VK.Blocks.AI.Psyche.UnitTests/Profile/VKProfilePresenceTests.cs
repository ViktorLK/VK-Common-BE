using VK.Blocks.AI.Psyche.UnitTests.Builders;

namespace VK.Blocks.AI.Psyche.UnitTests.Profile;

/// <summary>
/// Unit tests for <see cref="VKProfilePresence"/> aggregate root.
/// Follows AP.01, CS.01, and DL.01 rules.
/// </summary>
public sealed class VKProfilePresenceTests : VKUnitTestBase
{
    [Fact]
    public void Create_WithValidParameters_ReturnsSuccess()
    {
        // Arrange
        var id = new VKProfileId(Guid.NewGuid());

        // Act
        var result = VKProfilePresence.Create(id, "Alice", "en-US", description: "User prefers code-first answers");

        // Assert
        result.Should().BeSuccess();
        var profile = result.Value!;
        profile.Id.Should().Be(id);
        profile.DisplayName.Should().Be("Alice");
        profile.PreferredLanguage.Should().Be("en-US");
        profile.Description.Should().Be("User prefers code-first answers");
        profile.Coordinates.TagName.Should().BeNull();
    }

    [Fact]
    public void Create_WithEmptyId_ThrowsException()
    {
        // Act
        Action act = () => VKProfilePresence.Create(VKProfileId.Empty);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Rehydrate_WithValidParameters_RestoresAggregate()
    {
        // Arrange
        var id = new VKProfileId(Guid.NewGuid());
        var coordinates = new VKPromptCoordinates
        {
            RelativeDepth = VKPromptRelativeDepth.AfterDirective,
            DepthPriority = 10,
            TagName = "profile"
        };

        // Act
        var profile = VKProfilePresence.Rehydrate(id, "Bob", "ja-JP", "Japanese native speaker", coordinates, 20);

        // Assert
        profile.Id.Should().Be(id);
        profile.DisplayName.Should().Be("Bob");
        profile.PreferredLanguage.Should().Be("ja-JP");
        profile.Description.Should().Be("Japanese native speaker");
        profile.Coordinates.RelativeDepth.Should().Be(VKPromptRelativeDepth.AfterDirective);
        profile.Coordinates.DepthPriority.Should().Be(10);
        profile.Coordinates.TagName.Should().Be("profile");
        profile.TokenCount.Should().Be(20);
    }

    [Fact]
    public void UpdateSettings_WhenCalled_UpdatesSettings()
    {
        // Arrange
        var profile = new VKProfilePresenceBuilder().Build();

        // Act
        var result = profile.UpdateSettings("Charlie", "fr-FR");

        // Assert
        result.Should().BeSuccess();
        profile.DisplayName.Should().Be("Charlie");
        profile.PreferredLanguage.Should().Be("fr-FR");
    }

    [Fact]
    public void UpdateCoordinates_WhenCalled_UpdatesCoordinates()
    {
        // Arrange
        var profile = new VKProfilePresenceBuilder().Build();
        var newCoords = new VKPromptCoordinates { DepthPriority = 42 };

        // Act
        var result = profile.UpdateCoordinates(newCoords);

        // Assert
        result.Should().BeSuccess();
        profile.Coordinates.DepthPriority.Should().Be(42);
    }

    [Fact]
    public void UpdateDescription_WhenCalled_UpdatesDescription()
    {
        // Arrange
        var profile = new VKProfilePresenceBuilder().Build();

        // Act
        var result = profile.UpdateDescription("Updated bio");

        // Assert
        result.Should().BeSuccess();
        profile.Description.Should().Be("Updated bio");
    }

    [Fact]
    public void UpdateTokenCount_WhenCalled_UpdatesTokenCount()
    {
        // Arrange
        var profile = new VKProfilePresenceBuilder().Build();

        // Act
        var result = profile.UpdateTokenCount(42);

        // Assert
        result.Should().BeSuccess();
        profile.TokenCount.Should().Be(42);
    }
}
