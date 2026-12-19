using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.AI.Psyche.UnitTests.Builders;
using VK.Blocks.AI.Psyche.Weaving.Internal;

namespace VK.Blocks.AI.Psyche.UnitTests.Weaving;

public sealed class DefaultTapestryWeavingTaskTests : VKUnitTestBase
{
    [Fact]
    public async Task ExecuteAsync_WithDirectiveAndUserInput_WeavesSystemAndUserMessages()
    {
        // Arrange
        GetMock<IVKTokenCounter>()
            .Setup(t => t.CountTokens(It.IsAny<string>()))
            .Returns(5);

        var options = new VKWeavingOptions();
        var task = new DefaultTapestryWeavingTask(
            GetMockObject<IVKTokenCounter>(),
            options,
            GetMockObject<ILogger<DefaultTapestryWeavingTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("User Question").BuildContext();

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Directive
        }.ToSegment("System Instruction"));

        // Act
        var result = await task.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        context.ResponseBuilder.Messages.Should().HaveCount(2);
        context.ResponseBuilder.Messages[0].Role.Should().Be(VKChatRole.System);
        context.ResponseBuilder.Messages[0].Content.Should().Contain("System Instruction");
        context.ResponseBuilder.Messages[1].Role.Should().Be(VKChatRole.User);
        context.ResponseBuilder.Messages[1].Content.Should().Be("User Question");
    }

    [Fact]
    public async Task ExecuteAsync_WithAbsoluteInjection_InsertsMessageAtDepth()
    {
        // Arrange
        GetMock<IVKTokenCounter>()
            .Setup(t => t.CountTokens(It.IsAny<string>()))
            .Returns(3);

        var options = new VKWeavingOptions();
        var task = new DefaultTapestryWeavingTask(
            GetMockObject<IVKTokenCounter>(),
            options,
            GetMockObject<ILogger<DefaultTapestryWeavingTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("User Msg").BuildContext();

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Knowledge,
            TimelineDepth = 1,
            DepthPriority = 1
        }.ToSegment("Injected Msg"));

        // Act
        var result = await task.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        context.ResponseBuilder.Messages.Should().HaveCount(2);
    }

    [Fact]
    public async Task ExecuteAsync_WhenEverythingEmpty_ReturnsEmptyActiveError()
    {
        // Arrange
        var options = new VKWeavingOptions();
        var task = new DefaultTapestryWeavingTask(
            GetMockObject<IVKTokenCounter>(),
            options,
            GetMockObject<ILogger<DefaultTapestryWeavingTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput(string.Empty).BuildContext();

        // Act
        var result = await task.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeFailure(VKWeavingErrors.EmptyActive);
    }

    [Fact]
    public async Task ExecuteAsync_WithEchoHistory_WeavesDialogueTurnsInOrder()
    {
        // Arrange
        GetMock<IVKTokenCounter>().Setup(t => t.CountTokens(It.IsAny<string>())).Returns(10);
        var options = new VKWeavingOptions();
        var task = new DefaultTapestryWeavingTask(
            GetMockObject<IVKTokenCounter>(),
            options,
            GetMockObject<ILogger<DefaultTapestryWeavingTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("Current Prompt").BuildContext();
        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 0,
            Role = VKChatRole.User,
            Content = "Turn 1 question"
        });
        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 1,
            Role = VKChatRole.Assistant,
            Content = "Turn 1 answer"
        });

        // Act
        var result = await task.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        context.ResponseBuilder.Messages.Should().HaveCount(3);
        context.ResponseBuilder.Messages[0].Content.Should().Be("Turn 1 question");
        context.ResponseBuilder.Messages[1].Content.Should().Be("Turn 1 answer");
        context.ResponseBuilder.Messages[2].Content.Should().Be("Current Prompt");
    }

    [Fact]
    public async Task ExecuteAsync_WithRelativeDepths_PositionsSectionsCorrectlyInSystemAndChat()
    {
        // Arrange
        GetMock<IVKTokenCounter>().Setup(t => t.CountTokens(It.IsAny<string>())).Returns(5);
        var options = new VKWeavingOptions();
        var task = new DefaultTapestryWeavingTask(
            GetMockObject<IVKTokenCounter>(),
            options,
            GetMockObject<ILogger<DefaultTapestryWeavingTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("User Prompt").BuildContext();

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Directive
        }.ToSegment("Directive Content"));

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Persona
        }.ToSegment("Persona Content"));

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Knowledge,
            RelativeDepth = VKPromptRelativeDepth.BeforeDirective
        }.ToSegment("Before Directive Injection"));

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Knowledge,
            RelativeDepth = VKPromptRelativeDepth.AfterDirective
        }.ToSegment("After Directive Injection"));

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Knowledge,
            RelativeDepth = VKPromptRelativeDepth.BeforePersona
        }.ToSegment("Before Persona Injection"));

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Knowledge,
            RelativeDepth = VKPromptRelativeDepth.AfterPersona
        }.ToSegment("After Persona Injection"));

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Knowledge,
            TimelineDepth = -1
        }.ToSegment("Before Echo Injection"));

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Knowledge,
            TimelineDepth = 1
        }.ToSegment("After Echo Injection"));
        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 0,
            Role = VKChatRole.Assistant,
            Content = "Echo History"
        });

        // Act
        var result = await task.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        var messages = context.ResponseBuilder.Messages;

        // Sequence of sections: BeforeDirective -> Directive -> AfterDirective -> BeforePersona -> Persona -> AfterPersona -> BeforeEcho -> Echo -> AfterEcho -> UserPrompt
        var idxBeforeDir = messages.FindIndex(m => m.Content.Contains("Before Directive Injection"));
        var idxDir = messages.FindIndex(m => m.Content.Contains("Directive Content"));
        var idxAfterDir = messages.FindIndex(m => m.Content.Contains("After Directive Injection"));
        var idxBeforePer = messages.FindIndex(m => m.Content.Contains("Before Persona Injection"));
        var idxPer = messages.FindIndex(m => m.Content.Contains("Persona Content"));
        var idxAfterPer = messages.FindIndex(m => m.Content.Contains("After Persona Injection"));
        var idxBeforeEcho = messages.FindIndex(m => m.Content == "Before Echo Injection");
        var idxEcho = messages.FindIndex(m => m.Content == "Echo History");
        var idxAfterEcho = messages.FindIndex(m => m.Content == "After Echo Injection");
        var idxUserPrompt = messages.FindIndex(m => m.Content == "User Prompt");

        idxBeforeDir.Should().BeGreaterThan(-1);
        idxBeforeDir.Should().BeLessThan(idxDir);
        idxDir.Should().BeLessThan(idxAfterDir);
        idxAfterDir.Should().BeLessThan(idxBeforePer);
        idxBeforePer.Should().BeLessThan(idxPer);
        idxPer.Should().BeLessThan(idxAfterPer);
        idxAfterPer.Should().BeLessThan(idxBeforeEcho);
        idxBeforeEcho.Should().BeLessThan(idxEcho);
        idxEcho.Should().BeLessThan(idxAfterEcho);
        idxAfterEcho.Should().BeLessThan(idxUserPrompt);
    }

    [Fact]
    public async Task ExecuteAsync_WithTagName_WrapsContentInXmlTag()
    {
        // Arrange
        GetMock<IVKTokenCounter>().Setup(t => t.CountTokens(It.IsAny<string>())).Returns(5);
        var options = new VKWeavingOptions();
        var task = new DefaultTapestryWeavingTask(
            GetMockObject<IVKTokenCounter>(),
            options,
            GetMockObject<ILogger<DefaultTapestryWeavingTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("Question").BuildContext();
        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Knowledge,
            TagName = "custom_context"
        }.ToSegment("Context data"));

        // Act
        var result = await task.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        context.ResponseBuilder.Messages[0].Content.Should().Contain("<custom_context>");
        context.ResponseBuilder.Messages[0].Content.Should().Contain("Context data");
        context.ResponseBuilder.Messages[0].Content.Should().Contain("</custom_context>");
    }

    [Fact]
    public async Task ExecuteAsync_WithPreWrappedTagName_DoesNotDoubleWrap()
    {
        // Arrange
        GetMock<IVKTokenCounter>().Setup(t => t.CountTokens(It.IsAny<string>())).Returns(5);
        var options = new VKWeavingOptions();
        var task = new DefaultTapestryWeavingTask(
            GetMockObject<IVKTokenCounter>(),
            options,
            GetMockObject<ILogger<DefaultTapestryWeavingTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("Question").BuildContext();
        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Knowledge,
            TagName = "custom_context"
        }.ToSegment("<custom_context>Already wrapped</custom_context>"));

        // Act
        var result = await task.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        context.ResponseBuilder.Messages[0].Content.Should().Be("<custom_context>Already wrapped</custom_context>");
    }

    [Fact]
    public async Task ExecuteAsync_WithPreWrappedDirectivesAndPersonas_DoesNotDoubleWrapXml()
    {
        // Arrange
        GetMock<IVKTokenCounter>().Setup(t => t.CountTokens(It.IsAny<string>())).Returns(5);
        var task = new DefaultTapestryWeavingTask(
            GetMockObject<IVKTokenCounter>(),
            new VKWeavingOptions(),
            GetMockObject<ILogger<DefaultTapestryWeavingTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("Question").BuildContext();
        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Directive,
            TagName = "system_directive"
        }.ToSegment("<system_directive>\nDirectives here\n</system_directive>"));

        context.AddSegment(new VKPromptCoordinates
        {
            Tier = VKPromptTierType.Persona,
            TagName = "persona"
        }.ToSegment("<persona>\nPersona here\n</persona>"));

        // Act
        var result = await task.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        var systemContent = context.ResponseBuilder.Messages[0].Content;
        // Verify exactly one pair of system_directive tags
        systemContent.IndexOf("<system_directive>", StringComparison.Ordinal)
            .Should().Be(systemContent.LastIndexOf("<system_directive>", StringComparison.Ordinal));
        systemContent.IndexOf("<persona>", StringComparison.Ordinal)
            .Should().Be(systemContent.LastIndexOf("<persona>", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExecuteAsync_WithContiguousSameTagSegments_CoalescesIntoSingleXmlRootElement()
    {
        // Arrange
        GetMock<IVKTokenCounter>().Setup(t => t.CountTokens(It.IsAny<string>())).Returns(5);
        var task = new DefaultTapestryWeavingTask(
            GetMockObject<IVKTokenCounter>(),
            new VKWeavingOptions(),
            GetMockObject<ILogger<DefaultTapestryWeavingTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("Question").BuildContext();

        // Seg 1: AfterDirective, Priority 10, TagName = "knowledge"
        context.AddSegment(new VKPromptCoordinates
        {
            RelativeDepth = VKPromptRelativeDepth.AfterDirective,
            DepthPriority = 10,
            TagName = "knowledge"
        }.ToSegment("Fact 2"));

        // Seg 2: BeforeDirective, Priority 5, TagName = "intro"
        context.AddSegment(new VKPromptCoordinates
        {
            RelativeDepth = VKPromptRelativeDepth.BeforeDirective,
            DepthPriority = 5,
            TagName = "intro"
        }.ToSegment("Intro Text"));

        // Seg 3: AfterDirective, Priority 5, TagName = "knowledge"
        context.AddSegment(new VKPromptCoordinates
        {
            RelativeDepth = VKPromptRelativeDepth.AfterDirective,
            DepthPriority = 5,
            TagName = "knowledge"
        }.ToSegment("Fact 1"));

        // Act
        var result = await task.ExecuteAsync(context, CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        context.ResponseBuilder.Messages.Should().HaveCount(3);

        // Verify intro message comes before knowledge message
        var introMsg = context.ResponseBuilder.Messages[0];
        var knowledgeMsg = context.ResponseBuilder.Messages[1];

        introMsg.Content.Should().Contain("<intro>");
        introMsg.Content.Should().Contain("Intro Text");

        // Verify Fact 1 and Fact 2 are coalesced into a single <knowledge> tag (not two separate <knowledge> tags)
        var knowledgeContent = knowledgeMsg.Content;
        var knowledgePos = knowledgeContent.IndexOf("<knowledge>", StringComparison.Ordinal);
        knowledgePos.Should().BeGreaterThan(-1);
        knowledgePos.Should().Be(knowledgeContent.LastIndexOf("<knowledge>", StringComparison.Ordinal));
        knowledgeContent.Should().Contain("Fact 1");
        knowledgeContent.Should().Contain("Fact 2");
    }
}
