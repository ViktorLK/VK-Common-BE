using System;
using System.Collections.Generic;
using FluentAssertions;
using VK.Blocks.AI.Common.Shared;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Common.Shared;

public sealed class ChatHistoryHelperTests : VKUnitTestBase
{
    [Fact]
    public void TrimHistory_NullHistory_ThrowsArgumentNullException()
    {
        // Arrange
        List<VKChatMessage> history = null!;

        // Act
        var act = () => ChatHistoryHelper.TrimHistory(history, 5);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(2, 5)]
    [InlineData(3, 3)]
    public void TrimHistory_CountLessThanOrEqualMaxMessages_LeavesHistoryUntouched(int messageCount, int maxMessages)
    {
        // Arrange
        var history = new List<VKChatMessage>();
        for (var i = 0; i < messageCount; i++)
        {
            history.Add(VKChatMessage.FromText(VKChatRole.User, $"msg-{i}"));
        }
        var snapshot = history.ToArray();

        // Act
        ChatHistoryHelper.TrimHistory(history, maxMessages);

        // Assert
        history.Should().Equal(snapshot);
    }

    [Fact]
    public void TrimHistory_CountExceedsMaxWithSystemPromptAtIndexZero_PreservesSystemPromptAndNewestMessages()
    {
        // Arrange
        var system = VKChatMessage.FromText(VKChatRole.System, "You are helpful.");
        var u1 = VKChatMessage.FromText(VKChatRole.User, "u1");
        var a1 = VKChatMessage.FromText(VKChatRole.Assistant, "a1");
        var u2 = VKChatMessage.FromText(VKChatRole.User, "u2");
        var a2 = VKChatMessage.FromText(VKChatRole.Assistant, "a2");
        var history = new List<VKChatMessage> { system, u1, a1, u2, a2 };

        // Act
        ChatHistoryHelper.TrimHistory(history, 3);

        // Assert
        history.Should().Equal(system, u2, a2);
    }

    [Fact]
    public void TrimHistory_CountExceedsMaxWithoutSystemPrompt_TrimsOldestFromIndexZero()
    {
        // Arrange
        var u1 = VKChatMessage.FromText(VKChatRole.User, "u1");
        var a1 = VKChatMessage.FromText(VKChatRole.Assistant, "a1");
        var u2 = VKChatMessage.FromText(VKChatRole.User, "u2");
        var a2 = VKChatMessage.FromText(VKChatRole.Assistant, "a2");
        var history = new List<VKChatMessage> { u1, a1, u2, a2 };

        // Act
        ChatHistoryHelper.TrimHistory(history, 2);

        // Assert
        history.Should().Equal(u2, a2);
    }
}

