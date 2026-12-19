using System;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Common.Models;

public sealed class VKAIErrorMapperTests : VKUnitTestBase
{
    [Fact]
    public void Map_ArgumentException_ReturnsInvalidRequest()
    {
        // Arrange
        var exception = new ArgumentException("Invalid temperature value.");

        // Act
        var error = VKAIErrorMapper.Map(exception);

        // Assert
        error.Code.Should().Be(VKAIErrors.InvalidRequest().Code);
        error.Description.Should().Be(exception.Message);
    }

    [Fact]
    public void Map_ArgumentNullException_ReturnsInvalidRequest()
    {
        // Arrange
        var exception = new ArgumentNullException("messages");

        // Act
        var error = VKAIErrorMapper.Map(exception);

        // Assert
        error.Code.Should().Be(VKAIErrors.InvalidRequest().Code);
        error.Description.Should().Be(exception.Message);
    }

    [Fact]
    public void Map_TimeoutException_ReturnsTimeout()
    {
        // Arrange
        var exception = new TimeoutException("Gateway timed out.");

        // Act
        var error = VKAIErrorMapper.Map(exception);

        // Assert
        error.Should().Be(VKAIErrors.Timeout);
    }

    [Fact]
    public void Map_OperationCanceledException_ReturnsTimeout()
    {
        // Arrange
        var exception = new TaskCanceledException("Operation was canceled.");

        // Act
        var error = VKAIErrorMapper.Map(exception);

        // Assert
        error.Should().Be(VKAIErrors.Timeout);
    }

    [Theory]
    [InlineData("HTTP 429 from upstream")]
    [InlineData("Rate Limit exceeded for tier")]
    [InlineData("Too Many Requests received")]
    public void Map_RateLimitMessage_ReturnsQuotaExceeded(string message)
    {
        // Arrange
        var exception = new InvalidOperationException(message);

        // Act
        var error = VKAIErrorMapper.Map(exception);

        // Assert
        error.Should().Be(VKAIErrors.QuotaExceeded);
    }

    [Theory]
    [InlineData("Status code 401")]
    [InlineData("Unauthorized caller")]
    [InlineData("Provided API Key is invalid")]
    public void Map_AuthenticationMessage_ReturnsAuthenticationFailed(string message)
    {
        // Arrange
        var exception = new InvalidOperationException(message);

        // Act
        var error = VKAIErrorMapper.Map(exception);

        // Assert
        error.Should().Be(VKAIErrors.AuthenticationFailed);
    }

    [Theory]
    [InlineData("Blocked by Content Filter")]
    [InlineData("Safety policy triggered")]
    [InlineData("Sensitive material rejected")]
    public void Map_ContentSafetyMessage_ReturnsContentFiltered(string message)
    {
        // Arrange
        var exception = new InvalidOperationException(message);

        // Act
        var error = VKAIErrorMapper.Map(exception);

        // Assert
        error.Should().Be(VKAIErrors.ContentFiltered);
    }

    [Fact]
    public void Map_GenericException_ReturnsEngineError()
    {
        // Arrange
        var exception = new InvalidOperationException("Unexpected socket failure.");

        // Act
        var error = VKAIErrorMapper.Map(exception);

        // Assert
        error.Should().Be(VKAIErrors.EngineError(exception.Message));
    }
}

