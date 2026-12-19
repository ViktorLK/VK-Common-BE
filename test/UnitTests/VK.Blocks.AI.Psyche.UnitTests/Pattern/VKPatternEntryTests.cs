using VK.Blocks.AI.Psyche.UnitTests.Builders;

namespace VK.Blocks.AI.Psyche.UnitTests.Pattern;

/// <summary>
/// Unit tests for <see cref="VKPatternEntry"/> aggregate root.
/// Follows AP.01, CS.01, and DL.01 rules.
/// </summary>
public sealed class VKPatternEntryTests : VKUnitTestBase
{
    [Fact]
    public void Create_WithValidParameters_ReturnsSuccess()
    {
        // Arrange
        var id = new VKPatternId(Guid.NewGuid());
        var segment = new VKPromptCoordinates { DepthPriority = 10 }.ToSegment("Pattern content");

        // Act
        var result = VKPatternEntry.Create(id, segment);

        // Assert
        result.Should().BeSuccess();
        var pattern = result.Value!;
        pattern.Id.Should().Be(id);
        pattern.Payload.Content.Should().Be("Pattern content");
        pattern.Coordinates.DepthPriority.Should().Be(10);
    }

    [Fact]
    public void Create_WithEmptyId_ThrowsException()
    {
        // Act
        Action act = () => VKPatternEntry.Create(VKPatternId.Empty, VKPromptCoordinates.Default.ToSegment("C"));

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Rehydrate_WithValidParameters_RestoresAggregate()
    {
        // Arrange
        var id = new VKPatternId(Guid.NewGuid());
        var segment = VKPromptCoordinates.Default.ToSegment("Rehydrated");

        // Act
        var pattern = VKPatternEntry.Rehydrate(id, segment);

        // Assert
        pattern.Id.Should().Be(id);
        pattern.Payload.Content.Should().Be("Rehydrated");
    }

    [Fact]
    public void UpdateSegment_WhenCalled_UpdatesSegment()
    {
        // Arrange
        var pattern = new VKPatternEntryBuilder()
            .WithContent("Initial")
            .Build();

        var newSegment = new VKPromptCoordinates { DepthPriority = 20 }.ToSegment("Updated");

        // Act
        var result = pattern.UpdateSegment(newSegment);

        // Assert
        result.Should().BeSuccess();
        pattern.Payload.Content.Should().Be("Updated");
        pattern.Coordinates.DepthPriority.Should().Be(20);
    }

    [Fact]
    public void Create_WithNullSegment_ThrowsArgumentNullException()
    {
        // Act
        Action act = () => VKPatternEntry.Create(new VKPatternId(Guid.NewGuid()), null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void UpdateTokenCount_WithValidCount_UpdatesSegmentTokenCount()
    {
        // Arrange
        var pattern = new VKPatternEntryBuilder().Build();

        // Act
        var result = pattern.UpdateTokenCount(45);

        // Assert
        result.Should().BeSuccess();
        pattern.Payload.TokenCount.Should().Be(45);
    }

    [Fact]
    public void UpdateTokenCount_WithNegativeCount_ClampsToZero()
    {
        // Arrange
        var pattern = new VKPatternEntryBuilder().Build();

        // Act
        var result = pattern.UpdateTokenCount(-10);

        // Assert
        result.Should().BeSuccess();
        pattern.Payload.TokenCount.Should().Be(0);
    }

    [Fact]
    public void UpdateTokenCount_WhenSegmentIsNull_DoesNotThrow()
    {
        // Arrange
        var pattern = VKPatternEntry.Rehydrate(new VKPatternId(Guid.NewGuid()), (VKPromptCoordinates)null!, (VKPromptPayload)null!);

        // Act & Assert
        pattern.UpdateTokenCount(50).Should().BeSuccess();
    }
}
