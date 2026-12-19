using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.AI.Guardrails.Content.Internal;
using VK.Blocks.AI.Guardrails.Injection.Internal;
using VK.Blocks.AI.Guardrails.Privacy.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Guardrails.Internal;

public sealed class NoOpGuardrailsTests : VKUnitTestBase
{
    private static NoOpModerationEngine CreateSut() => new();

    private static DefaultInjectionDetector CreateInjectionDetectorSut() => new();

    private static NoOpPrivacyFilter CreatePrivacyFilterSut() => new();

    [Fact]
    public async Task CheckContentAsync_AnyContent_ReturnsNotFlagged()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.CheckContentAsync("Sample text to moderate.");

        // Assert
        result.Should().BeSuccess();
        result.Value.IsFlagged.Should().BeFalse();
        result.Value.FlaggedReason.Should().BeNull();
    }

    [Fact]
    public async Task DetectAsync_BenignPrompt_ReturnsNoInjectionDetected()
    {
        // Arrange
        var sut = CreateInjectionDetectorSut();

        // Act
        var result = await sut.DetectAsync("Hello, please summarize this article.");

        // Assert
        result.Should().BeSuccess();
        result.Value.IsInjectionDetected.Should().BeFalse();
        result.Value.ConfidenceScore.Should().Be(0.0f);
        result.Value.DetectedPatternType.Should().BeNull();
    }

    [Fact]
    public async Task MaskAsync_AnyText_ReturnsOriginalTextWithEmptyEntities()
    {
        // Arrange
        var sut = CreatePrivacyFilterSut();
        const string input = "Contact alice@example.com for details.";

        // Act
        var result = await sut.MaskAsync(input);

        // Assert
        result.Should().BeSuccess();
        result.Value.MaskedText.Should().Be(input);
        result.Value.Entities.Should().BeEmpty();
    }
}
