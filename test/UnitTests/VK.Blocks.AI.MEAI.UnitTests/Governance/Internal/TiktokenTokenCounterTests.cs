using FluentAssertions;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Governance.Internal;

public sealed class TiktokenTokenCounterTests : VKUnitTestBase
{
    private static TiktokenTokenCounter CreateSut() => new();

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void CountTokens_WhenTextIsNullOrEmpty_ReturnsZero(string? text)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var count = sut.CountTokens(text!);

        // Assert
        count.Should().Be(0);
    }

    [Fact]
    public void CountTokens_WhenTextIsValid_ReturnsPositiveCount()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var count = sut.CountTokens("Hello, world! This is a test.", "gpt-4o");

        // Assert
        count.Should().BeGreaterThan(0);
    }

    [Fact]
    public void CountTokens_WhenModelIsUnknown_FallsBackGracefully()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var count = sut.CountTokens("Fallback model tokenization test", "unknown-custom-model-xyz");

        // Assert
        count.Should().BeGreaterThan(0);
    }
}
