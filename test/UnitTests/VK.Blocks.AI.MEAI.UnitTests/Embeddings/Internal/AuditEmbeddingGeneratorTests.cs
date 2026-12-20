using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.AI.MEAI.Embeddings.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Embeddings.Internal;

public sealed class AuditEmbeddingGeneratorTests : VKUnitTestBase
{
    private AuditEmbeddingGenerator CreateSut(TimeProvider? timeProvider = null)
        => new(
            GetMockObject<IEmbeddingGenerator<string, Embedding<float>>>(),
            NullLogger<AuditEmbeddingGenerator>.Instance,
            timeProvider);

    [Fact]
    public async Task GenerateAsync_WhenInnerSucceeds_ReturnsGeneratedEmbeddings()
    {
        // Arrange
        var expected = new GeneratedEmbeddings<Embedding<float>>(
            new[] { new Embedding<float>(new[] { 1.0f, 2.0f }) });

        GetMock<IEmbeddingGenerator<string, Embedding<float>>>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<IEnumerable<string>>(),
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var sut = CreateSut(TimeProvider.System);

        // Act
        var result = await sut.GenerateAsync(new[] { "hello" });

        // Assert
        result.Should().BeSameAs(expected);
    }

    [Fact]
    public async Task GenerateAsync_WhenInnerThrows_RethrowsException()
    {
        // Arrange
        GetMock<IEmbeddingGenerator<string, Embedding<float>>>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<IEnumerable<string>>(),
                null,
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Inner failure"));

        var sut = CreateSut();

        // Act
        Func<Task> act = () => sut.GenerateAsync(new[] { "hello" });

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Inner failure");
    }
}
