using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Moq;
using VK.Blocks.AI.MEAI.Embeddings.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Embeddings.Internal;

public sealed class DefaultEmbeddingsEngineTests : VKUnitTestBase
{
    private DefaultEmbeddingsEngine CreateSut()
        => new(GetMockObject<IEmbeddingGenerator<string, Embedding<float>>>());

    [Fact]
    public async Task GenerateAsync_WhenValidText_ReturnsSuccessWithVector()
    {
        // Arrange
        var expectedVector = new ReadOnlyMemory<float>(new[] { 0.1f, 0.2f, 0.3f });
        var generated = new GeneratedEmbeddings<Embedding<float>>(
            new[] { new Embedding<float>(expectedVector) });

        GetMock<IEmbeddingGenerator<string, Embedding<float>>>()
            .Setup(g => g.GenerateAsync(
                It.Is<IEnumerable<string>>(v => System.Linq.Enumerable.SequenceEqual(v, new[] { "hello" })),
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(generated);

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("hello");

        // Assert
        result.Should().BeSuccess();
        result.Value.Values.ToArray().Should().Equal(0.1f, 0.2f, 0.3f);
    }

    [Fact]
    public async Task GenerateAsync_WhenGeneratedIsEmpty_ReturnsEmbeddingFailed()
    {
        // Arrange
        var empty = new GeneratedEmbeddings<Embedding<float>>();

        GetMock<IEmbeddingGenerator<string, Embedding<float>>>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<IEnumerable<string>>(),
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(empty);

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("hello");

        // Assert
        result.Should().BeFailure(VKAIErrors.EmbeddingFailed);
    }

    [Fact]
    public async Task GenerateAsync_WhenGeneratorThrows_ReturnsFailureResult()
    {
        // Arrange
        GetMock<IEmbeddingGenerator<string, Embedding<float>>>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<IEnumerable<string>>(),
                null,
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Embedding error"));

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("hello");

        // Assert
        result.Should().BeFailure();
    }
}
