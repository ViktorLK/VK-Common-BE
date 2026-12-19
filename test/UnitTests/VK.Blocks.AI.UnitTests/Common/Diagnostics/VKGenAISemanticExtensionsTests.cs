using System.Diagnostics;
using FluentAssertions;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Common.Diagnostics;

public sealed class VKGenAISemanticExtensionsTests : VKUnitTestBase
{
    [Fact]
    public void SetGenAiSystem_LiveActivity_SetsTagAndReturnsSameActivity()
    {
        // Arrange
        using var activity = new Activity("genai-test").Start();

        // Act
        var returned = activity.SetGenAiSystem("openai");

        // Assert
        returned.Should().BeSameAs(activity);
        activity.GetTagItem(VKGenAISemanticExtensions.SystemKey).Should().Be("openai");
    }

    [Fact]
    public void SetGenAiSystem_NullActivity_ReturnsNull()
    {
        // Arrange
        Activity? activity = null;

        // Act
        var returned = activity.SetGenAiSystem("openai");

        // Assert
        returned.Should().BeNull();
    }

    [Fact]
    public void SetGenAiSessionId_LiveAndNullActivity_SetsTagOrReturnsNull()
    {
        // Arrange
        using var activity = new Activity("genai-test").Start();
        Activity? nullActivity = null;

        // Act
        var liveResult = activity.SetGenAiSessionId("sess-123");
        var nullResult = nullActivity.SetGenAiSessionId("sess-123");

        // Assert
        liveResult.Should().BeSameAs(activity);
        activity.GetTagItem(VKGenAISemanticExtensions.SessionIdKey).Should().Be("sess-123");
        nullResult.Should().BeNull();
    }

    [Fact]
    public void SetGenAiRequestModel_LiveAndNullActivity_SetsTagOrReturnsNull()
    {
        // Arrange
        using var activity = new Activity("genai-test").Start();
        Activity? nullActivity = null;

        // Act
        var liveResult = activity.SetGenAiRequestModel("gpt-6-astra");
        var nullResult = nullActivity.SetGenAiRequestModel("gpt-6-astra");

        // Assert
        liveResult.Should().BeSameAs(activity);
        activity.GetTagItem(VKGenAISemanticExtensions.RequestModelKey).Should().Be("gpt-6-astra");
        nullResult.Should().BeNull();
    }

    [Fact]
    public void SetGenAiResponseModel_LiveAndNullActivity_SetsTagOrReturnsNull()
    {
        // Arrange
        using var activity = new Activity("genai-test").Start();
        Activity? nullActivity = null;

        // Act
        var liveResult = activity.SetGenAiResponseModel("gpt-6-astra-2026");
        var nullResult = nullActivity.SetGenAiResponseModel("gpt-6-astra-2026");

        // Assert
        liveResult.Should().BeSameAs(activity);
        activity.GetTagItem(VKGenAISemanticExtensions.ResponseModelKey).Should().Be("gpt-6-astra-2026");
        nullResult.Should().BeNull();
    }

    [Fact]
    public void SetGenAiTokens_WithoutExplicitTotal_ComputesTotalAndSetsTags()
    {
        // Arrange
        using var activity = new Activity("genai-test").Start();

        // Act
        var returned = activity.SetGenAiTokens(120, 80);

        // Assert
        returned.Should().BeSameAs(activity);
        activity.GetTagItem(VKGenAISemanticExtensions.InputTokensKey).Should().Be(120);
        activity.GetTagItem(VKGenAISemanticExtensions.OutputTokensKey).Should().Be(80);
        activity.GetTagItem(VKGenAISemanticExtensions.TotalTokensKey).Should().Be(200);
    }

    [Fact]
    public void SetGenAiTokens_WithExplicitTotalAndNullActivity_UsesExplicitTotalOrReturnsNull()
    {
        // Arrange
        using var activity = new Activity("genai-test").Start();
        Activity? nullActivity = null;

        // Act
        var liveResult = activity.SetGenAiTokens(120, 80, 250);
        var nullResult = nullActivity.SetGenAiTokens(120, 80, 250);

        // Assert
        liveResult.Should().BeSameAs(activity);
        activity.GetTagItem(VKGenAISemanticExtensions.InputTokensKey).Should().Be(120);
        activity.GetTagItem(VKGenAISemanticExtensions.OutputTokensKey).Should().Be(80);
        activity.GetTagItem(VKGenAISemanticExtensions.TotalTokensKey).Should().Be(250);
        nullResult.Should().BeNull();
    }

    [Fact]
    public void SetGenAiError_LiveAndNullActivity_SetsErrorStatusAndTagOrReturnsNull()
    {
        // Arrange
        using var activity = new Activity("genai-test").Start();
        Activity? nullActivity = null;

        // Act
        var liveResult = activity.SetGenAiError("AI.Timeout", "Timed out");
        var nullResult = nullActivity.SetGenAiError("AI.Timeout", "Timed out");

        // Assert
        liveResult.Should().BeSameAs(activity);
        activity.Status.Should().Be(ActivityStatusCode.Error);
        activity.StatusDescription.Should().Be("Timed out");
        activity.GetTagItem(VKGenAISemanticExtensions.ErrorCodeKey).Should().Be("AI.Timeout");
        nullResult.Should().BeNull();
    }

    [Fact]
    public void SetGenAiOk_LiveAndNullActivity_SetsOkStatusOrReturnsNull()
    {
        // Arrange
        using var activity = new Activity("genai-test").Start();
        Activity? nullActivity = null;

        // Act
        var liveResult = activity.SetGenAiOk();
        var nullResult = nullActivity.SetGenAiOk();

        // Assert
        liveResult.Should().BeSameAs(activity);
        activity.Status.Should().Be(ActivityStatusCode.Ok);
        nullResult.Should().BeNull();
    }
}

