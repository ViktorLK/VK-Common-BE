using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using VK.Blocks.Authorization.Permissions.Internal;
using VK.Blocks.Authorization;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.Permissions.Internal;

public sealed class PermissionHandlerTests
{
    private readonly Mock<IVKPermissionProvider> _provider1Mock;
    private readonly Mock<IVKPermissionProvider> _provider2Mock;
    private readonly Mock<ILogger<PermissionHandler>> _loggerMock;
    private readonly VKAuthorizationOptions _globalOptions;

    public PermissionHandlerTests()
    {
        _provider1Mock = new Mock<IVKPermissionProvider>();
        _provider2Mock = new Mock<IVKPermissionProvider>();
        _loggerMock = new Mock<ILogger<PermissionHandler>>();
        _globalOptions = new VKAuthorizationOptions
        {
            SuperAdminRole = "SuperAdmin",
            RoleClaimType = VKAuthorizationClaimTypes.Role
        };

        _loggerMock.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    [Fact]
    public async Task HasPermissionsAsync_ShouldLogGranted_WhenPermissionIsFound()
    {
        // Arrange
        var user = CreateUser();
        _provider1Mock
            .Setup(p => p.HasPermissionAsync(user, "Read", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(true));

        var handler = CreateHandler();

        // Act
        await handler.HasPermissionAsync(user, "Read");

        // Assert
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("granted") || v.ToString()!.Contains("succeeded")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task HasPermissionsAsync_ShouldLogError_WhenProviderFailsAll()
    {
        // Arrange
        var user = CreateUser();
        var error = new VKError("Auth.Error", "Provider failure", VKErrorType.Failure);

        _provider1Mock
            .Setup(p => p.HasPermissionAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<bool>(error));
        _provider2Mock
            .Setup(p => p.HasPermissionAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<bool>(error));

        var handler = CreateHandler();

        // Act
        await handler.HasPermissionAsync(user, "Read");

        // Assert
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Error occurred while checking permission")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task HasPermissionsAsync_WhenSuperAdmin_ShouldBypass()
    {
        // Arrange
        var user = CreateUser("SuperAdmin");
        var handler = CreateHandler();

        // Act
        var result = await handler.HasPermissionAsync(user, "SecretPermission");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
        _provider1Mock.Verify(p => p.HasPermissionAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private PermissionHandler CreateHandler()
    {
        return new PermissionHandler(
            [_provider1Mock.Object, _provider2Mock.Object],
            _globalOptions,
            new VKPermissionOptions(),
            _loggerMock.Object);
    }

    private static ClaimsPrincipal CreateUser(string? role = null)
    {
        var identity = new ClaimsIdentity("Test");
        if (role is not null)
        {
            identity.AddClaim(new Claim(VKAuthorizationClaimTypes.Role, role));
        }
        return new ClaimsPrincipal(identity);
    }
}

