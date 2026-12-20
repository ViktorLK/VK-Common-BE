using System.Diagnostics;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using NSubstitute;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.Common;

public sealed class VKAuthorizationExtensionsTests
{
    private readonly VKAuthorizationOptions _options = new()
    {
        SuperAdminRole = "SuperAdmin",
        RoleClaimType = ClaimTypes.Role
    };

    [Fact]
    public void IsSuperAdmin_WhenUserHasRole_ReturnsTrue()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Role, "SuperAdmin")
        ]));

        // Act
        var result = user.IsSuperAdmin(_options);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void IsSuperAdmin_WhenUserDoesNotHaveRole_ReturnsFalse()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Role, "User")
        ]));

        // Act
        var result = user.IsSuperAdmin(_options);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsSuperAdmin_WhenSuperAdminRoleNotSet_ReturnsFalse()
    {
        // Arrange
        var options = new VKAuthorizationOptions { SuperAdminRole = null! };
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Role, "SuperAdmin")
        ]));

        // Act
        var result = user.IsSuperAdmin(options);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void RecordEvaluation_RecordsDurationAndDecision()
    {
        // Arrange
        var sw = Stopwatch.StartNew();
        var result = VKResult.Success(true);
        var policyName = "TestPolicy";

        // Act
        sw.RecordEvaluation(policyName, result);

        // Assert
        sw.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void ApplyResult_WhenSuccessAndTrue_SucceedsRequirement()
    {
        // Arrange
        var requirement = Substitute.For<IVKAuthorizationRequirement>();
        var context = new AuthorizationHandlerContext([requirement], new ClaimsPrincipal(), null);
        var handler = Substitute.For<IAuthorizationHandler>();
        var result = VKResult.Success(true);

        // Act
        context.ApplyResult(requirement, result, handler);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public void ApplyResult_WhenSuccessAndFalse_FailsWithDefaultError()
    {
        // Arrange
        var error = new VKError("Auth.Failed", "Access denied");
        var requirement = Substitute.For<IVKAuthorizationRequirement>();
        requirement.DefaultError.Returns(error);
        var context = new AuthorizationHandlerContext([requirement], new ClaimsPrincipal(), null);
        var handler = Substitute.For<IAuthorizationHandler>();
        var result = VKResult.Success(false);

        // Act
        context.ApplyResult(requirement, result, handler);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        context.FailureReasons.Should().Contain(f => f.Handler == handler && f.Message == error.Description);
    }

    [Fact]
    public void ApplyResult_WhenFailure_FailsWithResultError()
    {
        // Arrange
        var error = new VKError("Infra.VKError", "Infrastructure failure");
        var requirement = Substitute.For<IVKAuthorizationRequirement>();
        var context = new AuthorizationHandlerContext([requirement], new ClaimsPrincipal(), null);
        var handler = Substitute.For<IAuthorizationHandler>();
        var result = VKResult.Failure<bool>(error);

        // Act
        context.ApplyResult(requirement, result, handler);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        context.FailureReasons.Should().Contain(f => f.Handler == handler && f.Message == error.Description);
    }
}

