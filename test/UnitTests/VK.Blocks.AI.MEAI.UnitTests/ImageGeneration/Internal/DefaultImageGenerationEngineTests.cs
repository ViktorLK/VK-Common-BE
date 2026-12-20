#pragma warning disable MEAI001

using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.AI.MEAI.ImageGeneration.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.ImageGeneration.Internal;

public sealed class DefaultImageGenerationEngineTests : VKUnitTestBase
{
    private DefaultImageGenerationEngine CreateSut(TimeProvider? timeProvider = null)
        => new(
            GetMockObject<IImageGenerator>(),
            new ServiceCollection().BuildServiceProvider(),
            timeProvider);

    [Fact]
    public async Task GenerateAsync_WhenUriContentReturned_ReturnsSuccessWithUrl()
    {
        // Arrange
        var uri = new Uri("https://example.com/image.png");
        var response = new ImageGenerationResponse([new UriContent(uri, "image/png")]);

        GetMock<IImageGenerator>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<ImageGenerationRequest>(),
                It.IsAny<ImageGenerationOptions>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("A sunset");

        // Assert
        result.Should().BeSuccess();
        result.Value.ImageSource.Should().Be("https://example.com/image.png");
        result.Value.MimeType.Should().Be("image/png");
    }

    [Fact]
    public async Task GenerateAsync_WhenDataContentReturned_ReturnsSuccessWithBase64AndPngMimeType()
    {
        // Arrange
        var bytes = new byte[] { 1, 2, 3, 4 };
        var response = new ImageGenerationResponse([new DataContent(bytes, "image/png")]);

        GetMock<IImageGenerator>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<ImageGenerationRequest>(),
                It.IsAny<ImageGenerationOptions>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("A cat");

        // Assert
        result.Should().BeSuccess();
        result.Value.ImageSource.Should().Be(Convert.ToBase64String(bytes));
        result.Value.MimeType.Should().Be("image/png");
    }

    [Fact]
    public async Task GenerateAsync_WhenArgsProvided_MapsOptionsCorrectly()
    {
        // Arrange
        ImageGenerationOptions? capturedOptions = null;
        var response = new ImageGenerationResponse([new DataContent(new byte[] { 1, 2 }, "image/png")]);

        GetMock<IImageGenerator>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<ImageGenerationRequest>(),
                It.IsAny<ImageGenerationOptions>(),
                It.IsAny<CancellationToken>()))
            .Callback<ImageGenerationRequest, ImageGenerationOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(response);

        var args = new VKImageGenerationArgs
        {
            ModelId = "dall-e-3",
            Width = 1024,
            Height = 768,
            AspectRatio = "4:3"
        };

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("A mountain", args);

        // Assert
        result.Should().BeSuccess();
        capturedOptions.Should().NotBeNull();
        capturedOptions!.ModelId.Should().Be("dall-e-3");
        capturedOptions.ImageSize.Should().Be(new System.Drawing.Size(1024, 768));
        capturedOptions.AdditionalProperties!["AspectRatio"].Should().Be("4:3");
    }

    [Fact]
    public async Task GenerateAsync_WhenGeneratorThrows_ReturnsFailureResult()
    {
        // Arrange
        GetMock<IImageGenerator>()
            .Setup(g => g.GenerateAsync(
                It.IsAny<ImageGenerationRequest>(),
                It.IsAny<ImageGenerationOptions>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Image gen failed"));

        var sut = CreateSut();

        // Act
        var result = await sut.GenerateAsync("A dog");

        // Assert
        result.Should().BeFailure();
    }
}
