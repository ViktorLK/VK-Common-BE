using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Moq;
using FluentAssertions;
using VK.Blocks.Authorization;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.Authorization.Entitlements;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.MultiTenancy.UnitTests.Authorization;

public sealed class VKTenantFeatureAuthorizationHandlerTests
{
    private readonly Mock<IVKTenantFeatureEvaluator> _featureEvaluatorMock;
    private readonly Mock<IVKTenantContext> _tenantContextMock;
    private readonly Mock<ILogger<TenantFeatureAuthorizationHandler>> _loggerMock;
    private readonly TenantFeatureAuthorizationHandler _handler;

    public VKTenantFeatureAuthorizationHandlerTests()
    {
        _featureEvaluatorMock = new Mock<IVKTenantFeatureEvaluator>();
        _tenantContextMock = new Mock<IVKTenantContext>();
        _loggerMock = new Mock<ILogger<TenantFeatureAuthorizationHandler>>();
        _handler = new TenantFeatureAuthorizationHandler(
            _featureEvaluatorMock.Object,
            _tenantContextMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenFeatureIsEnabled_ShouldSucceed()
    {
        // Arrange
        var requirement = new VKTenantFeatureRequirement("TestFeature");
        var user = new ClaimsPrincipal(new ClaimsIdentity());
        var context = new AuthorizationHandlerContext(new[] { requirement }, user, null);

        _featureEvaluatorMock.Setup(e => e.IsFeatureEnabledAsync("TestFeature", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(true));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenFeatureIsDisabled_ShouldFail()
    {
        // Arrange
        var requirement = new VKTenantFeatureRequirement("TestFeature");
        var user = new ClaimsPrincipal(new ClaimsIdentity());
        var context = new AuthorizationHandlerContext(new[] { requirement }, user, null);

        _featureEvaluatorMock.Setup(e => e.IsFeatureEnabledAsync("TestFeature", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(false));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        context.HasFailed.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenEvaluationFails_ShouldFail()
    {
        // Arrange
        var requirement = new VKTenantFeatureRequirement("TestFeature");
        var user = new ClaimsPrincipal(new ClaimsIdentity());
        var context = new AuthorizationHandlerContext(new[] { requirement }, user, null);

        _featureEvaluatorMock.Setup(e => e.IsFeatureEnabledAsync("TestFeature", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<bool>(VKError.Failure("Core.Internal.Unknown", "Unknown error")));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        context.HasFailed.Should().BeTrue();
    }
}
