using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Moq;
using VK.Blocks.Authorization.DynamicPolicies.Internal;
using VK.Blocks.Authorization.DynamicPolicies;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.DynamicPolicies.Internal;

public sealed class DynamicRequirementHandlerTests
{
    private readonly Mock<IVKDynamicPoliciesEvaluator> _evaluatorMock;
    private readonly DynamicRequirementHandler _handler;

    public DynamicRequirementHandlerTests()
    {
        _evaluatorMock = new Mock<IVKDynamicPoliciesEvaluator>();
        _handler = new DynamicRequirementHandler(_evaluatorMock.Object, new VKAuthorizationOptions(), NullLogger<DynamicRequirementHandler>.Instance);
    }

    [Fact]
    public async Task HandleAsync_WhenUserNotAuthenticated_ShouldNotFailAndNotSucceed()
    {
        // Arrange
        var requirement = new VKDynamicRequirement
        {
            Name = "Limit",
            Attribute = "UsageCount",
            Operator = "Equals",
            Value = 10
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity()); // Not authenticated
        var context = new AuthorizationHandlerContext([requirement], user, null);

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        _evaluatorMock.Verify(x => x.EvaluateAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<VKDynamicPoliciesArgs>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleAsync_WhenEvaluationSucceeds_ShouldSucceedRequirement()
    {
        // Arrange
        var requirement = new VKDynamicRequirement
        {
            Name = "Limit",
            Attribute = "UsageCount",
            Operator = "Equals",
            Value = 10
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity("TestAuth"));
        var context = new AuthorizationHandlerContext([requirement], user, null);

        _evaluatorMock.Setup(x => x.EvaluateAsync(user, It.IsAny<VKDynamicPoliciesArgs>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<VKResult<bool>>(VKResult.Success(true)));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_WhenEvaluationFails_ShouldNotSucceedRequirement()
    {
        // Arrange
        var requirement = new VKDynamicRequirement
        {
            Name = "Limit",
            Attribute = "UsageCount",
            Operator = "Equals",
            Value = 10
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity("TestAuth"));
        var context = new AuthorizationHandlerContext([requirement], user, null);

        _evaluatorMock.Setup(x => x.EvaluateAsync(user, It.IsAny<VKDynamicPoliciesArgs>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<VKResult<bool>>(VKResult.Failure<bool>(new VKError("Test", "VKError"))));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_ShouldCallEvaluator_WithCorrectToken()
    {
        // Arrange
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = "Exists", Value = "Val" };
        var user = new ClaimsPrincipal(new ClaimsIdentity("TestAuth"));
        var context = new AuthorizationHandlerContext([requirement], user, null);

        _evaluatorMock.Setup(x => x.EvaluateAsync(user, It.IsAny<VKDynamicPoliciesArgs>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<VKResult<bool>>(VKResult.Success(true)));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        _evaluatorMock.Verify(x => x.EvaluateAsync(user, It.Is<VKDynamicPoliciesArgs>(a => a.Requirement == requirement), CancellationToken.None), Times.Once);
    }
}
