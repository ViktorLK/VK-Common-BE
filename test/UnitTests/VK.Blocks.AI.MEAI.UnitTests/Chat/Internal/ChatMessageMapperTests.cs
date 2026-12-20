using System;
using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.AI;
using VK.Blocks.AI.MEAI.Chat.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Chat.Internal;

public sealed class ChatMessageMapperTests : VKUnitTestBase
{
    [Fact]
    public void Map_WithMultipleMessages_MapsAllMessages()
    {
        // Arrange
        var messages = new List<VKChatMessage>
        {
            new() { Role = VKChatRole.System, Content = "You are helpful." },
            new() { Role = VKChatRole.User, Content = "Hello" }
        };

        // Act
        var result = ChatMessageMapper.Map(messages);

        // Assert
        result.Should().HaveCount(2);
        result[0].Role.Should().Be(ChatRole.System);
        result[0].Text.Should().Be("You are helpful.");
        result[1].Role.Should().Be(ChatRole.User);
        result[1].Text.Should().Be("Hello");
    }

    [Fact]
    public void MapSingle_WithMultiModalParts_MapsTextUriDataAndReasoning()
    {
        // Arrange
        var base64 = Convert.ToBase64String(new byte[] { 1, 2, 3 });
        var message = new VKChatMessage
        {
            Role = VKChatRole.User,
            Parts =
            [
                new VKTextPart { Text = "Look at this" },
                new VKImagePart { ImageSource = "https://example.com/a.png", MimeType = "image/png" },
                new VKImagePart { ImageSource = $"data:image/jpeg;base64,{base64}" },
                new VKReasoningPart { Reasoning = "Thinking..." }
            ]
        };

        // Act
        var result = ChatMessageMapper.MapSingle(message);

        // Assert
        result.Role.Should().Be(ChatRole.User);
        result.Contents.Should().HaveCount(4);
        result.Contents[0].Should().BeOfType<TextContent>().Which.Text.Should().Be("Look at this");
        result.Contents[1].Should().BeOfType<UriContent>().Which.Uri.Should().Be(new Uri("https://example.com/a.png"));
        result.Contents[2].Should().BeOfType<DataContent>().Which.MediaType.Should().Be("image/jpeg");
        result.Contents[3].Should().BeOfType<TextReasoningContent>().Which.Text.Should().Be("Thinking...");
    }

    [Fact]
    public void MapToVKResponse_WithValidChatResponse_MapsContentAndUsage()
    {
        // Arrange
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, "World"))
        {
            ModelId = "gpt-4o",
            Usage = new UsageDetails { InputTokenCount = 12, OutputTokenCount = 8, TotalTokenCount = 20 }
        };

        // Act
        var result = ChatMessageMapper.MapToVKResponse(response);

        // Assert
        result.Message.Content.Should().Be("World");
        result.Message.ModelId.Should().Be("gpt-4o");
        result.Usage.Should().NotBeNull();
        result.Usage!.InputTokens.Should().Be(12);
        result.Usage.OutputTokens.Should().Be(8);
        result.Usage.TotalTokens.Should().Be(20);
    }
}
