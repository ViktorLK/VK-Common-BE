using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using VK.Blocks.Authorization.Roles.Internal;
using VK.Blocks.Authorization;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.Roles.Internal;

public sealed class RoleHandlerTests
{
    private readonly Mock<IVKRoleProvider> _roleProviderMock;
    private readonly Mock<ILogger<RoleHandler>> _loggerMock;
    private readonly VKAuthorizationOptions _globalOptions;
    private readonly RoleHandler _handler;

    public RoleHandlerTests()
    {
        _roleProviderMock = new Mock<IVKRoleProvider>();
        _loggerMock = new Mock<ILogger<RoleHandler>>();
        _globalOptions = new VKAuthorizationOptions();
        _handler = new RoleHandler([_roleProviderMock.Object], _globalOptions, new VKRoleOptions(), _loggerMock.Object);

        _loggerMock.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenUnauthenticated_ShouldReturnEarly()
    {
        // Arrange
        var requirement = new VKRoleRequirement(["Admin"]);
        var user = new ClaimsPrincipal(new ClaimsIdentity());
        var context = new AuthorizationHandlerContext([requirement], user, null);

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        _roleProviderMock.Verify(p => p.IsInRoleAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HasRolesAsync_WhenOneRoleMatches_ShouldReturnTrue()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        _roleProviderMock.Setup(p => p.IsInRoleAsync(user, "Admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(false));
        _roleProviderMock.Setup(p => p.IsInRoleAsync(user, "User", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(true));

        // Act
        var result = await _handler.HasRolesAsync(user, new VKRoleArgs { Roles = ["Admin", "User"] });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
        _roleProviderMock.Verify(p => p.IsInRoleAsync(user, "Admin", It.IsAny<CancellationToken>()), Times.Once);
        _roleProviderMock.Verify(p => p.IsInRoleAsync(user, "User", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HasRolesAsync_WhenProviderFails_ShouldReturnFailure()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        var error = new VKError("Provider.VKError", "Fail");
        _roleProviderMock.Setup(p => p.IsInRoleAsync(user, "Admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<bool>(error));

        // Act
        var result = await _handler.HasRolesAsync(user, new VKRoleArgs { Roles = ["Admin"] });

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.FirstError.Should().Be(error);
    }

    [Fact]
    public async Task HasRolesAsync_ShouldLogSuccess_WhenGranted()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        _roleProviderMock.Setup(p => p.IsInRoleAsync(user, "Admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(true));

        // Act
        await _handler.HasRolesAsync(user, new VKRoleArgs { Roles = ["Admin"] });

        // Assert
        _loggerMock.Verify(
            x => x.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task HasRolesAsync_ShouldLogFailure_WhenDenied()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        _roleProviderMock.Setup(p => p.IsInRoleAsync(user, "Admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(false));

        // Act
        await _handler.HasRolesAsync(user, new VKRoleArgs { Roles = ["Admin"] });

        // Assert
        _loggerMock.Verify(
            x => x.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                (Func<It.IsAnyType, Exception?, string>)It.IsAny<object>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task HasRolesAsync_ShouldPropagateCancellationToken()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        _roleProviderMock.Setup(p => p.IsInRoleAsync(user, "Admin", cts.Token))
            .ReturnsAsync(VKResult.Success(true));

        // Act
        await _handler.HasRolesAsync(user, new VKRoleArgs { Roles = ["Admin"] }, cts.Token);

        // Assert
        _roleProviderMock.Verify(p => p.IsInRoleAsync(user, "Admin", cts.Token), Times.Once);
    }

    [Fact]
    public async Task HasRolesAsync_WhenUserNameNull_ShouldUseUnknown()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity("Test")); // Authenticated but Name is null
        _roleProviderMock.Setup(p => p.IsInRoleAsync(user, "Admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(true));

        // Act
        await _handler.HasRoleAsync(user, "Admin");

        // Assert
        _roleProviderMock.Verify(p => p.IsInRoleAsync(user, "Admin", It.IsAny<CancellationToken>()), Times.Once);
    }
}

