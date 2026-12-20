using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Moq;
using VK.Blocks.AI.MEAI.Embeddings.Internal;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Embeddings.Internal;

public sealed class PrivacyEmbeddingGeneratorTests : VKUnitTestBase
{
    private PrivacyEmbeddingGenerator CreateSut()
        => new(
            GetMockObject<IEmbeddingGenerator<string, Embedding<float>>>(),
            GetMockObject<IVKPrivacyFilter>());

    [Fact]
    public async Task GenerateAsync_WhenMaskingSucceeds_PassesMaskedTextToInnerGenerator()
    {
        // Arrange
        IEnumerable<string>? capturedValues = null;
        var expected = new GeneratedEmbeddings<Embedding<float>>(
            new[] { new Embedding<float>(new[] { 0.5f }) });

        GetMock<IVKPrivacyFilter>()
            .Setup(f => f.MaskAsync("my email is a@b.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKPrivacyMaskingResult("my email is [EMAIL]", new List<VKPIIEntity>())));

        GetMock<IEmbeddingGenerator<string, Embedding<float>>>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<IEnumerable<string>>(),
                null,
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<string>, EmbeddingGenerationOptions?, CancellationToken>((vals, _, _) => capturedValues = vals.ToList())
            .ReturnsAsync(expected);

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync(new[] { "my email is a@b.com" });

        // Assert
        result.Should().BeSameAs(expected);
        capturedValues.Should().NotBeNull();
        capturedValues!.Should().ContainSingle().Which.Should().Be("my email is [EMAIL]");
    }

    [Fact]
    public async Task GenerateAsync_WhenInputIsWhitespace_SkipsMaskingAndPassesOriginal()
    {
        // Arrange
        IEnumerable<string>? capturedValues = null;
        var expected = new GeneratedEmbeddings<Embedding<float>>();

        GetMock<IEmbeddingGenerator<string, Embedding<float>>>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<IEnumerable<string>>(),
                null,
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<string>, EmbeddingGenerationOptions?, CancellationToken>((vals, _, _) => capturedValues = vals.ToList())
            .ReturnsAsync(expected);

        var sut = CreateSut();

        // Act
        await sut.GenerateAsync(new[] { "   " });

        // Assert
        GetMock<IVKPrivacyFilter>().Verify(
            f => f.MaskAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        capturedValues.Should().ContainSingle().Which.Should().Be("   ");
    }

    [Fact]
    public async Task GenerateAsync_WhenMaskingFails_ThrowsAISecurityException()
    {
        // Arrange
        GetMock<IVKPrivacyFilter>()
            .Setup(f => f.MaskAsync("raw text", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKPrivacyMaskingResult>(new VKError("PRIVACY.ERR", "Failed")));

        var sut = CreateSut();

        // Act
        Func<Task> act = () => sut.GenerateAsync(new[] { "raw text" });

        // Assert
        await act.Should().ThrowAsync<AISecurityException>();
        GetMock<IEmbeddingGenerator<string, Embedding<float>>>().Verify(
            g => g.GenerateAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<EmbeddingGenerationOptions?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
