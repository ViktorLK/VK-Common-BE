using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using VK.Blocks.AI.Prompting.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Prompting.Internal;

public sealed class PromptToolTests : VKUnitTestBase
{
    private static VKPromptToolOptions CreateDefaultOptions() => new()
    {
        PromptId = "summarize-prompt",
        PromptVersion = "1.0",
        Manifest = new VKAtomicToolManifest
        {
            Metadata = new VKAtomicToolMetadata
            {
                Name = "summarize",
                Description = "Summarizes input text."
            }
        }
    };

    private PromptTool CreateSut(VKPromptToolOptions? options = null) =>
        new(
            options ?? CreateDefaultOptions(),
            GetMockObject<IVKPromptRegistry>(),
            GetMockObject<IVKChatEngine>());

    [Fact]
    public void Manifest_WhenAccessed_ReturnsConfiguredManifest()
    {
        // Arrange
        var options = CreateDefaultOptions();
        var sut = CreateSut(options);

        // Act
        var manifest = sut.Manifest;

        // Assert
        manifest.Should().BeSameAs(options.Manifest);
        manifest.Metadata.Name.Should().Be("summarize");
    }

    [Fact]
    public async Task ExecuteAsync_HappyPath_RendersPromptAndReturnsChatResponseContent()
    {
        // Arrange
        var sut = CreateSut();
        var template = new VKPromptTemplate
        {
            Id = "summarize-prompt",
            Version = "1.0",
            Text = "Summarize: {{text}}",
            Role = VKChatRole.User
        };

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.GetTemplateAsync("summarize-prompt", "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(template));

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.RenderPromptAsync("summarize-prompt", It.IsAny<IDictionary<string, object?>?>(), "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success("Summarize: hello world"));

        IEnumerable<VKChatMessage>? sentMessages = null;
        var chatResponse = new VKChatResponse
        {
            Message = VKChatMessage.FromText(VKChatRole.Assistant, "Summary result")
        };

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendAsync(It.IsAny<IEnumerable<VKChatMessage>>(), null, It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<VKChatMessage>, VKChatArgs?, CancellationToken>((msgs, _, _) => sentMessages = msgs.ToList())
            .ReturnsAsync(VKResult.Success(chatResponse));

        var arguments = new Dictionary<string, object> { ["text"] = "hello world" };

        // Act
        var result = await sut.ExecuteAsync(arguments, new VKAtomicToolContext());

        // Assert
        result.Should().BeSuccess();
        result.Value.Content.Should().Be("Summary result");
        sentMessages.Should().ContainSingle();
        var sentMessage = sentMessages!.Single();
        sentMessage.Role.Should().Be(VKChatRole.User);
        sentMessage.Content.Should().Be("Summarize: hello world");
    }

    [Fact]
    public async Task ExecuteAsync_GetTemplateFails_ReturnsRenderFailedError()
    {
        // Arrange
        var sut = CreateSut();

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.GetTemplateAsync("summarize-prompt", "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKPromptTemplate>(VKError.NotFound("Prompt.NotFound", "Not found")));

        // Act
        var result = await sut.ExecuteAsync(new Dictionary<string, object>(), new VKAtomicToolContext());

        // Assert
        result.Should().BeFailure("PromptTool.RenderFailed");
        GetMock<IVKChatEngine>().Verify(
            x => x.SendAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_RenderPromptFails_ReturnsRenderFailedError()
    {
        // Arrange
        var sut = CreateSut();
        var template = new VKPromptTemplate
        {
            Id = "summarize-prompt",
            Version = "1.0",
            Text = "Summarize: {{text}}",
            Role = VKChatRole.System
        };

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.GetTemplateAsync("summarize-prompt", "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(template));

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.RenderPromptAsync("summarize-prompt", It.IsAny<IDictionary<string, object?>?>(), "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(VKError.Failure("Template.Error", "Render error")));

        // Act
        var result = await sut.ExecuteAsync(new Dictionary<string, object>(), new VKAtomicToolContext());

        // Assert
        result.Should().BeFailure("PromptTool.RenderFailed");
        GetMock<IVKChatEngine>().Verify(
            x => x.SendAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_ChatEngineFails_PropagatesChatError()
    {
        // Arrange
        var sut = CreateSut();
        var template = new VKPromptTemplate
        {
            Id = "summarize-prompt",
            Version = "1.0",
            Text = "Summarize",
            Role = VKChatRole.System
        };

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.GetTemplateAsync("summarize-prompt", "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(template));

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.RenderPromptAsync("summarize-prompt", It.IsAny<IDictionary<string, object?>?>(), "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success("Summarize"));

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendAsync(It.IsAny<IEnumerable<VKChatMessage>>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKChatResponse>(VKAIErrors.ProviderError));

        // Act
        var result = await sut.ExecuteAsync(new Dictionary<string, object>(), new VKAtomicToolContext());

        // Assert
        result.Should().BeFailure(VKAIErrors.ProviderError);
    }

    [Fact]
    public async Task ExecuteStreamingAsync_HappyPath_YieldsStreamChunks()
    {
        // Arrange
        var sut = CreateSut();
        var template = new VKPromptTemplate
        {
            Id = "summarize-prompt",
            Version = "1.0",
            Text = "Summarize",
            Role = VKChatRole.System
        };

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.GetTemplateAsync("summarize-prompt", "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(template));

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.RenderPromptAsync("summarize-prompt", It.IsAny<IDictionary<string, object?>?>(), "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success("Summarize"));

        var streamChunks = new[]
        {
            VKResult.Success(new VKChatStreamingResponse { Delta = "Part 1 " }),
            VKResult.Success(new VKChatStreamingResponse { Delta = "Part 2", IsFinal = true })
        };

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), null, It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable(streamChunks));

        // Act
        var chunks = new List<VKResult<VKAtomicToolStreamChunk>>();
        await foreach (var chunk in sut.ExecuteStreamingAsync(new Dictionary<string, object>(), new VKAtomicToolContext()))
        {
            chunks.Add(chunk);
        }

        // Assert
        chunks.Should().HaveCount(2);
        chunks[0].Should().BeSuccess();
        chunks[0].Value.Content.Should().Be("Part 1 ");
        chunks[1].Should().BeSuccess();
        chunks[1].Value.Content.Should().Be("Part 2");
    }

    [Fact]
    public async Task ExecuteStreamingAsync_RenderFails_YieldsRenderFailedErrorAndStops()
    {
        // Arrange
        var sut = CreateSut();

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.GetTemplateAsync("summarize-prompt", "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKPromptTemplate>(VKError.NotFound("Prompt.NotFound", "Missing")));

        // Act
        var chunks = new List<VKResult<VKAtomicToolStreamChunk>>();
        await foreach (var chunk in sut.ExecuteStreamingAsync(new Dictionary<string, object>(), new VKAtomicToolContext()))
        {
            chunks.Add(chunk);
        }

        // Assert
        chunks.Should().ContainSingle();
        chunks[0].Should().BeFailure("PromptTool.RenderFailed");
        GetMock<IVKChatEngine>().Verify(
            x => x.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ExecuteStreamingAsync_ChatEngineStreamFails_PropagatesErrorAndStops()
    {
        // Arrange
        var sut = CreateSut();
        var template = new VKPromptTemplate
        {
            Id = "summarize-prompt",
            Version = "1.0",
            Text = "Summarize",
            Role = VKChatRole.System
        };

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.GetTemplateAsync("summarize-prompt", "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(template));

        GetMock<IVKPromptRegistry>()
            .Setup(x => x.RenderPromptAsync("summarize-prompt", It.IsAny<IDictionary<string, object?>?>(), "1.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success("Summarize"));

        var streamChunks = new[]
        {
            VKResult.Success(new VKChatStreamingResponse { Delta = "Partial" }),
            VKResult.Failure<VKChatStreamingResponse>(VKAIErrors.Timeout),
            VKResult.Success(new VKChatStreamingResponse { Delta = "Should not reach" })
        };

        GetMock<IVKChatEngine>()
            .Setup(x => x.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), null, It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable(streamChunks));

        // Act
        var chunks = new List<VKResult<VKAtomicToolStreamChunk>>();
        await foreach (var chunk in sut.ExecuteStreamingAsync(new Dictionary<string, object>(), new VKAtomicToolContext()))
        {
            chunks.Add(chunk);
        }

        // Assert
        chunks.Should().HaveCount(2);
        chunks[0].Should().BeSuccess();
        chunks[0].Value.Content.Should().Be("Partial");
        chunks[1].Should().BeFailure(VKAIErrors.Timeout);
    }

    private static async IAsyncEnumerable<VKResult<VKChatStreamingResponse>> ToAsyncEnumerable(
        IEnumerable<VKResult<VKChatStreamingResponse>> items,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return item;
        }
    }
}
