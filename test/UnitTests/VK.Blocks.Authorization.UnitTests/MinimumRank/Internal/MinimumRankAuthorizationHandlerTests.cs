using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using VK.Blocks.Authorization.MinimumRank.Internal;
using VK.Blocks.Authorization;

namespace VK.Blocks.Authorization.UnitTests.MinimumRank.Internal;

public sealed class MinimumRankAuthorizationHandlerTests
{
    private readonly Mock<IVKRankProvider> _rankProviderMock;
    private readonly Mock<ILogger<MinimumRankAuthorizationHandler>> _loggerMock;
    private readonly VKAuthorizationOptions _options;

    public MinimumRankAuthorizationHandlerTests()
    {
        _rankProviderMock = new Mock<IVKRankProvider>();
        _loggerMock = new Mock<ILogger<MinimumRankAuthorizationHandler>>();
        _options = new VKAuthorizationOptions
        {
            SuperAdminRole = "SuperAdmin",
            RoleClaimType = VKAuthorizationClaimTypes.Role
        };
        _loggerMock.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenUnauthenticated_ShouldReturnEarly()
    {
        // Arrange
        var handler = CreateHandler();
        var requirement = new VKMinimumRankRequirement(1, typeof(VKEmployeeRank));
        var user = new ClaimsPrincipal(new ClaimsIdentity()); // Unauthenticated
        var context = new AuthorizationHandlerContext([requirement], user, null);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        _rankProviderMock.Verify(p => p.GetRankAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenRankReached_ShouldSucceed()
    {
        // Arrange
        _rankProviderMock
            .Setup(p => p.GetRankAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("2");

        var handler = CreateHandler();
        var requirement = new VKMinimumRankRequirement(2, typeof(VKEmployeeRank)); // Requires 2, has 2
        var user = CreateUser();
        var context = new AuthorizationHandlerContext([requirement], user, null);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenRankTooLow_ShouldFail()
    {
        // Arrange
        _rankProviderMock
            .Setup(p => p.GetRankAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("1");

        var handler = CreateHandler();
        var requirement = new VKMinimumRankRequirement(2, typeof(VKEmployeeRank)); // Requires 2, has 1
        var user = CreateUser();
        var context = new AuthorizationHandlerContext([requirement], user, null);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenSuperAdmin_ShouldBypass()
    {
        // Arrange
        _rankProviderMock
            .Setup(p => p.GetRankAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("0"); // Low rank

        var handler = CreateHandler();
        var requirement = new VKMinimumRankRequirement(2, typeof(VKEmployeeRank));
        var user = CreateUser("SuperAdmin");
        var context = new AuthorizationHandlerContext([requirement], user, null);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HasMinimumRankAsync_WhenSuperAdmin_ShouldBypassAndReturnTrue()
    {
        // Arrange
        var user = CreateUser("SuperAdmin");
        var handler = CreateHandler();

        // Act
        var result = await handler.HasMinimumRankAsync(user, new VKMinimumRankArgs { MinimumRank = 100 });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task HasMinimumRankAsync_WhenRankMissing_ShouldReturnFalse()
    {
        // Arrange
        var user = CreateUser();
        _rankProviderMock.Setup(p => p.GetRankAsync(user, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);
        var handler = CreateHandler();

        // Act
        var result = await handler.HasMinimumRankAsync(user, new VKMinimumRankArgs { MinimumRank = 10 });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    [Fact]
    public async Task HasMinimumRankAsync_WhenRankIsValidEnumAndGrants_ShouldReturnTrue()
    {
        // Arrange
        var user = CreateUser();
        _rankProviderMock.Setup(p => p.GetRankAsync(user, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Senior");
        var handler = CreateHandler();

        // Act
        var result = await handler.HasMinimumRankAsync(user, new VKMinimumRankArgs { MinimumRank = (int)VKEmployeeRank.Junior, EnumType = typeof(VKEmployeeRank) });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task HasMinimumRankAsync_ShouldLogSuccess_WhenGranted()
    {
        // Arrange
        var user = CreateUser();
        _rankProviderMock.Setup(p => p.GetRankAsync(user, It.IsAny<CancellationToken>()))
            .ReturnsAsync("20");
        var handler = CreateHandler();

        // Act
        await handler.HasMinimumRankAsync(user, new VKMinimumRankArgs { MinimumRank = 10 });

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
    public async Task HasMinimumRankAsync_ShouldLogFailure_WhenDenied()
    {
        // Arrange
        var user = CreateUser();
        _rankProviderMock.Setup(p => p.GetRankAsync(user, It.IsAny<CancellationToken>()))
            .ReturnsAsync("5");
        var handler = CreateHandler();

        // Act
        await handler.HasMinimumRankAsync(user, new VKMinimumRankArgs { MinimumRank = 10 });

        // Assert
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("denied") || v.ToString()!.Contains("failed")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeastOnce);
    }

    private MinimumRankAuthorizationHandler CreateHandler()
    {
        return new MinimumRankAuthorizationHandler(
            _rankProviderMock.Object,
            _options,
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

