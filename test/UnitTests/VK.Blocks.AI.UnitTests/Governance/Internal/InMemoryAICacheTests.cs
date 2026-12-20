using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.AI.Governance.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Governance.Internal;

public sealed class InMemoryAICacheTests : VKUnitTestBase
{
    private static InMemoryAICache CreateSut() => new();

    [Fact]
    public async Task SetAsync_AndGetAsync_ValidKeyAndValue_ReturnsStoredValue()
    {
        // Arrange
        var sut = CreateSut();
        const string key = "prompt-key-1";
        const string expectedResponse = "cached-response";

        // Act
        var setResult = await sut.SetAsync(key, expectedResponse);
        var getResult = await sut.GetAsync(key);

        // Assert
        setResult.Should().BeSuccessWithValue(true);
        getResult.Should().BeSuccessWithValue(expectedResponse);
    }

    [Fact]
    public async Task GetAsync_CacheMiss_ReturnsCacheNotFoundFailure()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.GetAsync("non-existent-key");

        // Assert
        result.Should().BeFailure(VKAIErrors.CacheNotFound);
    }

    [Fact]
    public async Task GetAsync_CancelledToken_ReturnsTimeoutFailure()
    {
        // Arrange
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var result = await sut.GetAsync("prompt-key", cts.Token);

        // Assert
        result.Should().BeFailure(VKAIErrors.Timeout);
    }

    [Fact]
    public async Task SetAsync_CancelledToken_ReturnsTimeoutFailure()
    {
        // Arrange
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var result = await sut.SetAsync("prompt-key", "value", cts.Token);

        // Assert
        result.Should().BeFailure(VKAIErrors.Timeout);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetAsync_NullOrWhitespaceKey_ThrowsArgumentException(string? invalidKey)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = async () => await sut.GetAsync(invalidKey!);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SetAsync_NullOrWhitespaceKey_ThrowsArgumentException(string? invalidKey)
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = async () => await sut.SetAsync(invalidKey!, "value");

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task SetAsync_NullResponse_ThrowsArgumentNullException()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = async () => await sut.SetAsync("valid-key", null!);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>();
    }
}
