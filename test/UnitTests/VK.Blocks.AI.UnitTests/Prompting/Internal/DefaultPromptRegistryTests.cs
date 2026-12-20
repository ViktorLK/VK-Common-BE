using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.AI.Prompting.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Prompting.Internal;

public sealed class DefaultPromptRegistryTests : VKUnitTestBase
{
    private DefaultPromptRegistry CreateSut(params IVKPromptProvider[] providers)
    {
        var effectiveProviders = providers.Length > 0
            ? providers
            : [GetMockObject<IVKPromptProvider>()];

        return new DefaultPromptRegistry(
            effectiveProviders,
            GetMockObject<IVKPromptTemplateEngine>(),
            NullLogger<DefaultPromptRegistry>.Instance);
    }

    [Fact]
    public async Task GetTemplateAsync_FirstProviderFailsAndSecondSucceeds_FallbacksToSecondProvider()
    {
        // Arrange
        var expectedTemplate = new VKPromptTemplate
        {
            Id = "greeting",
            Version = "1.0",
            Text = "Hello {{Name}}",
            Role = VKChatRole.System
        };

        GetMock<IVKPromptProvider>()
            .Setup(x => x.GetPromptAsync("greeting", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKPromptTemplate>(VKError.NotFound("Prompt.NotFound", "Missing")));

        var secondProvider = new StubPromptProvider(
            (_, _, _) => Task.FromResult(VKResult.Success(expectedTemplate)));

        var sut = CreateSut(GetMockObject<IVKPromptProvider>(), secondProvider);

        // Act
        var result = await sut.GetTemplateAsync("greeting");

        // Assert
        result.Should().BeSuccessWithValue(expectedTemplate);
    }

    [Fact]
    public async Task GetTemplateAsync_NoProviderSucceeds_ReturnsPromptNotFoundFailure()
    {
        // Arrange
        GetMock<IVKPromptProvider>()
            .Setup(x => x.GetPromptAsync("missing", "2.0", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKPromptTemplate>(VKError.NotFound("Prompt.NotFound", "Not found")));

        var sut = CreateSut();

        // Act
        var result = await sut.GetTemplateAsync("missing", "2.0");

        // Assert
        result.Should().BeFailure("Prompt.NotFound");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetTemplateAsync_NullOrWhitespacePromptId_ThrowsArgumentException(string? invalidPromptId)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = async () => await sut.GetTemplateAsync(invalidPromptId!);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task RenderPromptAsync_TemplateFound_MergesDefaultVariablesWithOverridesAndRenders()
    {
        // Arrange
        var template = new VKPromptTemplate
        {
            Id = "welcome",
            Version = "1.0",
            Text = "Hi {{User}} from {{Region}} ({{Role}})",
            Role = VKChatRole.System,
            DefaultVariables = new Dictionary<string, object?>
            {
                ["User"] = "DefaultUser",
                ["Region"] = "JP"
            }
        };

        GetMock<IVKPromptProvider>()
            .Setup(x => x.GetPromptAsync("welcome", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(template));

        IDictionary<string, object?>? capturedVariables = null;
        GetMock<IVKPromptTemplateEngine>()
            .Setup(x => x.RenderAsync(template.Text, It.IsAny<IDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .Callback<string, IDictionary<string, object?>?, CancellationToken>((_, vars, _) => capturedVariables = vars)
            .ReturnsAsync(VKResult.Success("Hi Alice from JP (Admin)"));

        var sut = CreateSut();
        var overrides = new Dictionary<string, object?>
        {
            ["User"] = "Alice",
            ["Role"] = "Admin"
        };

        // Act
        var result = await sut.RenderPromptAsync("welcome", overrides);

        // Assert
        result.Should().BeSuccessWithValue("Hi Alice from JP (Admin)");
        capturedVariables.Should().NotBeNull();
        capturedVariables!["User"].Should().Be("Alice");
        capturedVariables["Region"].Should().Be("JP");
        capturedVariables["Role"].Should().Be("Admin");
    }

    [Fact]
    public async Task RenderPromptAsync_TemplateNotFound_ReturnsPromptNotFoundWithoutCallingEngine()
    {
        // Arrange
        GetMock<IVKPromptProvider>()
            .Setup(x => x.GetPromptAsync("missing", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKPromptTemplate>(VKError.NotFound("Prompt.NotFound", "Missing")));

        var sut = CreateSut();

        // Act
        var result = await sut.RenderPromptAsync("missing");

        // Assert
        result.Should().BeFailure("Prompt.NotFound");
        GetMock<IVKPromptTemplateEngine>().Verify(
            x => x.RenderAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object?>?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private sealed class StubPromptProvider : IVKPromptProvider
    {
        private readonly Func<string, string?, CancellationToken, Task<VKResult<VKPromptTemplate>>> _handler;

        public StubPromptProvider(Func<string, string?, CancellationToken, Task<VKResult<VKPromptTemplate>>> handler)
        {
            _handler = handler;
        }

        public Task<VKResult<VKPromptTemplate>> GetPromptAsync(
            string promptId,
            string? version = null,
            CancellationToken cancellationToken = default) =>
            _handler(promptId, version, cancellationToken);
    }
}
