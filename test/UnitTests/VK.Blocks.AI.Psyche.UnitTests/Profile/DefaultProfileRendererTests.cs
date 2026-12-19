using VK.Blocks.AI.Psyche.Profile.Internal;

namespace VK.Blocks.AI.Psyche.UnitTests.Profile;

/// <summary>
/// Unit tests for <see cref="DefaultProfileRenderer"/>.
/// Follows AP.01, CS.01, CS.03, and DL.01 rules.
/// </summary>
public sealed class DefaultProfileRendererTests : VKUnitTestBase
{
    private readonly DefaultProfileRenderer _renderer = new();

    [Fact]
    public void Render_WhenProfileIsNull_ThrowsArgumentNullException()
    {
        // Act
        Action act = () => _renderer.Render(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Render_WithAllFieldsPopulated_RendersCompleteXml()
    {
        // Arrange
        var profile = VKProfilePresence.Create(
            new VKProfileId(Guid.NewGuid()),
            displayName: "Test User",
            preferredLanguage: "ja-JP",
            description: "Software engineer working on cloud platforms.",
            coordinates: null,
            tokenCount: 10,
            addressingTerm: "Ro-san",
            interactionTone: VKInteractionTone.Friendly,
            responseVerbosity: VKResponseVerbosity.Detailed,
            emojiPolicy: VKEmojiPolicy.Rich).Value!;

        // Act
        var rendered = _renderer.Render(profile);

        // Assert
        rendered.Should().Contain("<output_language>ja-JP</output_language>");
        rendered.Should().Contain("<user_addressing>");
        rendered.Should().Contain("Ro-san");
        rendered.Should().Contain("</user_addressing>");
        rendered.Should().Contain("<interaction_tone>");
        rendered.Should().Contain(ProfileConstants.Directives.Tone.Friendly);
        rendered.Should().Contain("</interaction_tone>");
        rendered.Should().Contain("<response_verbosity>");
        rendered.Should().Contain(ProfileConstants.Directives.Verbosity.Detailed);
        rendered.Should().Contain("</response_verbosity>");
        rendered.Should().Contain("<emoji_policy>");
        rendered.Should().Contain(ProfileConstants.Directives.Emoji.Rich);
        rendered.Should().Contain("</emoji_policy>");
        rendered.Should().Contain("<custom_instructions>");
        rendered.Should().Contain("Software engineer working on cloud platforms.");
        rendered.Should().Contain("</custom_instructions>");
    }

    [Theory]
    [InlineData(VKInteractionTone.Concise, ProfileConstants.Directives.Tone.Concise)]
    [InlineData(VKInteractionTone.Friendly, ProfileConstants.Directives.Tone.Friendly)]
    [InlineData(VKInteractionTone.Academic, ProfileConstants.Directives.Tone.Academic)]
    [InlineData(VKInteractionTone.Professional, ProfileConstants.Directives.Tone.Professional)]
    public void Render_WithDifferentTones_RendersCorrectToneDirective(VKInteractionTone tone, string expectedDirective)
    {
        // Arrange
        var profile = VKProfilePresence.Create(
            new VKProfileId(Guid.NewGuid()),
            interactionTone: tone).Value!;

        // Act
        var rendered = _renderer.Render(profile);

        // Assert
        rendered.Should().Contain($"<interaction_tone>{expectedDirective}</interaction_tone>");
    }

    [Theory]
    [InlineData(VKResponseVerbosity.Concise, ProfileConstants.Directives.Verbosity.Concise)]
    [InlineData(VKResponseVerbosity.Detailed, ProfileConstants.Directives.Verbosity.Detailed)]
    [InlineData(VKResponseVerbosity.StepByStep, ProfileConstants.Directives.Verbosity.StepByStep)]
    [InlineData(VKResponseVerbosity.Standard, ProfileConstants.Directives.Verbosity.Standard)]
    public void Render_WithDifferentVerbosities_RendersCorrectVerbosityDirective(VKResponseVerbosity verbosity, string expectedDirective)
    {
        // Arrange
        var profile = VKProfilePresence.Create(
            new VKProfileId(Guid.NewGuid()),
            responseVerbosity: verbosity).Value!;

        // Act
        var rendered = _renderer.Render(profile);

        // Assert
        rendered.Should().Contain($"<response_verbosity>{expectedDirective}</response_verbosity>");
    }

    [Theory]
    [InlineData(VKEmojiPolicy.Minimal, ProfileConstants.Directives.Emoji.Minimal)]
    [InlineData(VKEmojiPolicy.Rich, ProfileConstants.Directives.Emoji.Rich)]
    [InlineData(VKEmojiPolicy.None, ProfileConstants.Directives.Emoji.None)]
    public void Render_WithDifferentEmojiPolicies_RendersCorrectEmojiDirective(VKEmojiPolicy emojiPolicy, string expectedDirective)
    {
        // Arrange
        var profile = VKProfilePresence.Create(
            new VKProfileId(Guid.NewGuid()),
            emojiPolicy: emojiPolicy).Value!;

        // Act
        var rendered = _renderer.Render(profile);

        // Assert
        rendered.Should().Contain($"<emoji_policy>{expectedDirective}</emoji_policy>");
    }

    [Fact]
    public void Render_WhenEmptyProfile_RendersEmptyString()
    {
        // Arrange
        var profile = VKProfilePresence.Create(new VKProfileId(Guid.NewGuid())).Value!;

        // Act
        var rendered = _renderer.Render(profile);

        // Assert
        rendered.Should().BeEmpty();
    }
}
