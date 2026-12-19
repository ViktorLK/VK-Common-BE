using System;
using FluentAssertions;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Chat.Messages.Models;

public sealed class VKChatMessageTests : VKUnitTestBase
{
    [Fact]
    public void FromText_ValidRoleAndText_CreatesMessage()
    {
        // Arrange
        var role = VKChatRole.User;
        var text = "Hello, world!";

        // Act
        var message = VKChatMessage.FromText(role, text);

        // Assert
        message.Role.Should().Be(role);
        message.Content.Should().Be(text);
        message.Parts.Should().ContainSingle()
            .Which.Should().BeOfType<VKTextPart>()
            .Which.Text.Should().Be(text);
    }

    [Fact]
    public void FromText_UndefinedRole_ThrowsArgumentException()
    {
        // Arrange
        var invalidRole = (VKChatRole)250;

        // Act
        var act = () => VKChatMessage.FromText(invalidRole, "hello");

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FromText_NullOrWhitespaceText_ThrowsArgumentException(string? text)
    {
        // Arrange & Act
        var act = () => VKChatMessage.FromText(VKChatRole.User, text!);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Content_GetterWhenNoTextPart_ReturnsEmptyString()
    {
        // Arrange
        var message = new VKChatMessage
        {
            Role = VKChatRole.User,
            Parts = [new VKImagePart { ImageSource = "https://example.com/a.png" }]
        };

        // Act
        var content = message.Content;

        // Assert
        content.Should().BeEmpty();
    }

    [Fact]
    public void Content_Init_ReplacesExistingTextPartWhilePreservingOtherParts()
    {
        // Arrange
        var imagePart = new VKImagePart { ImageSource = "https://example.com/a.png" };
        var reasoningPart = new VKReasoningPart { Reasoning = "thinking" };
        var original = new VKChatMessage
        {
            Role = VKChatRole.Assistant,
            Parts = [new VKTextPart { Text = "old" }, imagePart, reasoningPart]
        };

        // Act
        var updated = original with { Content = "new" };

        // Assert
        updated.Content.Should().Be("new");
        updated.Parts.Should().HaveCount(3);
        updated.Parts.Should().Contain(imagePart);
        updated.Parts.Should().Contain(reasoningPart);
        updated.Parts.Should().ContainSingle(p => p is VKTextPart)
            .Which.Should().BeOfType<VKTextPart>()
            .Which.Text.Should().Be("new");
    }

    [Fact]
    public void Content_InitWithNull_ThrowsArgumentNullException()
    {
        // Arrange & Act
        var act = () => new VKChatMessage
        {
            Role = VKChatRole.User,
            Content = null!
        };

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ReasoningContent_GetterWhenNoReasoningPart_ReturnsNull()
    {
        // Arrange
        var message = VKChatMessage.FromText(VKChatRole.Assistant, "answer");

        // Act
        var reasoning = message.ReasoningContent;

        // Assert
        reasoning.Should().BeNull();
    }

    [Fact]
    public void ReasoningContent_Init_ReplacesExistingReasoningPartWhilePreservingOtherParts()
    {
        // Arrange
        var textPart = new VKTextPart { Text = "answer" };
        var original = new VKChatMessage
        {
            Role = VKChatRole.Assistant,
            Parts = [textPart, new VKReasoningPart { Reasoning = "step 1" }]
        };

        // Act
        var updated = original with { ReasoningContent = "step 2" };

        // Assert
        updated.ReasoningContent.Should().Be("step 2");
        updated.Parts.Should().Contain(textPart);
        updated.Parts.Should().ContainSingle(p => p is VKReasoningPart)
            .Which.Should().BeOfType<VKReasoningPart>()
            .Which.Reasoning.Should().Be("step 2");
    }

    [Fact]
    public void Parts_Init_MergesExistingTextAndReasoningWhenNotDuplicatedInNewParts()
    {
        // Arrange
        var imagePart = new VKImagePart { ImageSource = "https://example.com/a.png" };

        // Act
        var message = new VKChatMessage
        {
            Role = VKChatRole.Assistant,
            Content = "hello",
            ReasoningContent = "thought",
            Parts = [imagePart]
        };

        // Assert
        message.Content.Should().Be("hello");
        message.ReasoningContent.Should().Be("thought");
        message.Parts.Should().HaveCount(3);
        message.Parts[0].Should().BeOfType<VKTextPart>().Which.Text.Should().Be("hello");
        message.Parts[1].Should().Be(imagePart);
        message.Parts[2].Should().BeOfType<VKReasoningPart>().Which.Reasoning.Should().Be("thought");
    }

    [Fact]
    public void Parts_Init_DoesNotDuplicateTextOrReasoningWhenAlreadyInNewParts()
    {
        // Arrange
        var newText = new VKTextPart { Text = "new-text" };
        var newReasoning = new VKReasoningPart { Reasoning = "new-thought" };

        // Act
        var message = new VKChatMessage
        {
            Role = VKChatRole.Assistant,
            Content = "old-text",
            ReasoningContent = "old-thought",
            Parts = [newText, newReasoning]
        };

        // Assert
        message.Content.Should().Be("new-text");
        message.ReasoningContent.Should().Be("new-thought");
        message.Parts.Should().Equal(newText, newReasoning);
    }

    [Fact]
    public void VKAITokenUsage_TotalTokens_ReturnsSumOfInputAndOutputTokens()
    {
        // Arrange
        var usage = new VKAITokenUsage
        {
            InputTokens = 1250,
            OutputTokens = 350,
            EstimatedCost = 0.015m
        };

        // Act
        var total = usage.TotalTokens;

        // Assert
        total.Should().Be(1600);
    }
}

