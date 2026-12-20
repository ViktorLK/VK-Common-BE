using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.Authorization.DynamicPolicies.Internal;
using VK.Blocks.Authorization.DynamicPolicies;
using VK.Blocks.Authorization;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.DynamicPolicies.Internal;

public sealed class DefaultDynamicPoliciesEvaluatorTests
{
    private readonly Mock<IVKDynamicPoliciesProvider> _providerMock;
    private readonly Mock<ILogger<DefaultDynamicPoliciesEvaluator>> _loggerMock;
    private readonly DefaultDynamicPoliciesEvaluator _evaluator;

    public DefaultDynamicPoliciesEvaluatorTests()
    {
        _providerMock = new Mock<IVKDynamicPoliciesProvider>();
        _loggerMock = new Mock<ILogger<DefaultDynamicPoliciesEvaluator>>();

        _loggerMock.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        _evaluator = new DefaultDynamicPoliciesEvaluator(_providerMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task EvaluateAsync_WhenProviderFails_ShouldReturnFailure()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = "Equals", Value = "Val" };
        var error = new VKError("ProviderError", "Msg");

        _providerMock.Setup(x => x.GetAttributeValueAsync(user, "Attr", It.IsAny<object?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string?>(error));

        // Act
        var result = await _evaluator.EvaluateAsync(user, new VKDynamicPoliciesArgs { Requirement = requirement });

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Should().Be(error);
    }

    [Theory]
    [InlineData("Equals", "Value", "Value", true)]
    [InlineData("Equals", "Value", "VALUE", true)]
    [InlineData("Equals", "", "", true)]
    [InlineData("Exists", "Value", null, true)]
    [InlineData("Contains", "Hello World", "Hello", true)]
    [InlineData("Contains", "Hello World", "WORLD", true)]
    [InlineData("Contains", "Hello World", "Other", false)]
    [InlineData("Contains", "", "", true)]
    public async Task EvaluateAsync_WithVariousOperators_ShouldReturnExpectedResult(string op, string providerValue, string? requirementValue, bool expected)
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = op, Value = requirementValue };

        _providerMock.Setup(x => x.GetAttributeValueAsync(user, "Attr", It.IsAny<object?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<string?>(providerValue));

        // Act
        var result = await _evaluator.EvaluateAsync(user, new VKDynamicPoliciesArgs { Requirement = requirement });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(expected);
    }

    [Fact]
    public async Task EvaluateAsync_WithInvalidOperator_ShouldReturnFailure()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = "Invalid", Value = "Val" };

        _providerMock.Setup(x => x.GetAttributeValueAsync(user, "Attr", It.IsAny<object?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<string?>("Val"));

        // Act
        var result = await _evaluator.EvaluateAsync(user, new VKDynamicPoliciesArgs { Requirement = requirement });

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Should().Be(VKAuthorizationErrors.InvalidOperator);
    }

    [Fact]
    public async Task EvaluateAsync_WhenOperatorIsExistsAndProviderReturnsValue_ShouldReturnTrue()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = "Exists" };

        _providerMock.Setup(x => x.GetAttributeValueAsync(user, "Attr", It.IsAny<object?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<string?>("Exists"));

        // Act
        var result = await _evaluator.EvaluateAsync(user, new VKDynamicPoliciesArgs { Requirement = requirement });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task EvaluateAsync_ShouldPropagateCancellationToken()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = "Exists" };

        _providerMock.Setup(x => x.GetAttributeValueAsync(user, "Attr", It.IsAny<object?>(), cts.Token))
            .ReturnsAsync(VKResult.Success<string?>("Value"));

        // Act
        await _evaluator.EvaluateAsync(user, new VKDynamicPoliciesArgs { Requirement = requirement }, cts.Token);

        // Assert
        _providerMock.Verify(x => x.GetAttributeValueAsync(user, "Attr", It.IsAny<object?>(), cts.Token), Times.Once);
    }

    [Fact]
    public async Task EvaluateAsync_ShouldLogInformation_WhenEvaluationSucceeded()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "TestUser") }, "Test"));
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = "Equals", Value = "Value" };

        _providerMock.Setup(x => x.GetAttributeValueAsync(user, "Attr", It.IsAny<object?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<string?>("Value"));

        // Act
        await _evaluator.EvaluateAsync(user, new VKDynamicPoliciesArgs { Requirement = requirement });

        // Assert
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Dynamic authorization succeeded")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task EvaluateAsync_ShouldLogWarning_WhenEvaluationFailed()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "TestUser") }, "Test"));
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = "Equals", Value = "Expected" };

        _providerMock.Setup(x => x.GetAttributeValueAsync(user, "Attr", It.IsAny<object?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<string?>("Mismatch"));

        // Act
        await _evaluator.EvaluateAsync(user, new VKDynamicPoliciesArgs { Requirement = requirement });

        // Assert
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Dynamic authorization failed")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task EvaluateAsync_ShouldLogError_WhenProviderFails()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "TestUser") }, "Test"));
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = "Equals", Value = "Value" };
        var error = new VKError("VKError.Code", "VKError.Desc");

        _providerMock.Setup(x => x.GetAttributeValueAsync(user, "Attr", It.IsAny<object?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string?>(error));

        // Act
        await _evaluator.EvaluateAsync(user, new VKDynamicPoliciesArgs { Requirement = requirement });

        // Assert
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("VKError occurred during dynamic authorization check")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
}
