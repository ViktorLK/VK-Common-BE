using System;
using System.Net;
using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using VK.Blocks.Authorization.InternalNetwork.Internal;
using VK.Blocks.Authorization;

namespace VK.Blocks.Authorization.UnitTests.InternalNetwork.Internal;

public sealed class InternalNetworkAuthorizationHandlerTests
{
    private readonly Mock<IVKIpAddressProvider> _ipProviderMock;
    private readonly Mock<ILogger<InternalNetworkAuthorizationHandler>> _loggerMock;
    private readonly VKAuthorizationOptions _options;
    private readonly VKInternalNetworkOptions _networkOptions;

    public InternalNetworkAuthorizationHandlerTests()
    {
        _ipProviderMock = new Mock<IVKIpAddressProvider>();
        _loggerMock = new Mock<ILogger<InternalNetworkAuthorizationHandler>>();
        _options = new VKAuthorizationOptions
        {
            SuperAdminRole = "SuperAdmin",
            RoleClaimType = VKAuthorizationClaimTypes.Role
        };
        _networkOptions = new VKInternalNetworkOptions { Enabled = true };
        _loggerMock.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenUnauthenticated_ShouldReturnEarly()
    {
        // Arrange
        var handler = CreateHandler();
        var requirement = new VKInternalNetworkRequirement(["127.0.0.1/32"]);
        var user = new ClaimsPrincipal(new ClaimsIdentity()); // Unauthenticated
        var context = new AuthorizationHandlerContext([requirement], user, null);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        _ipProviderMock.Verify(p => p.GetRemoteIpAddress(), Times.Never);
    }

    [Fact]
    public async Task IsInternalNetworkAsync_WhenSuperAdmin_ShouldBypass()
    {
        // Arrange
        var handler = CreateHandler();
        var user = CreateUser("SuperAdmin");

        // Act
        var result = await handler.IsInternalNetworkAsync(user, new VKInternalNetworkArgs { RemoteIp = IPAddress.Parse("8.8.8.8"), InternalCidrs = ["192.168.1.0/24"] });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
        _ipProviderMock.Verify(p => p.GetRemoteIpAddress(), Times.Never);
    }

    [Fact]
    public async Task IsInternalNetworkAsync_WhenIpCannotBeDetermined_ShouldFail()
    {
        // Arrange
        _ipProviderMock.Setup(p => p.GetRemoteIpAddress()).Returns((IPAddress?)null);
        var handler = CreateHandler();
        var user = CreateUser();

        // Act
        var result = await handler.IsInternalNetworkAsync(user);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    [Theory]
    [InlineData("192.168.1.5", "192.168.1.0/24", true)]
    [InlineData("192.168.2.5", "192.168.1.0/24", false)]
    [InlineData("10.0.0.1", "10.0.0.0/8", true)]
    [InlineData("127.0.0.1", "127.0.0.1/32", true)]
    public async Task IsInternalNetworkAsync_ShouldValidateCidrsCorrectly(string ipStr, string cidr, bool expected)
    {
        // Arrange
        var handler = CreateHandler();
        var ip = IPAddress.Parse(ipStr);
        var allowedCidrs = new[] { cidr };

        // Act
        var result = await handler.IsInternalNetworkAsync(args: new VKInternalNetworkArgs { RemoteIp = ip, InternalCidrs = allowedCidrs });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(expected);
    }

    [Fact]
    public async Task IsInternalNetworkAsync_ShouldLogGranted_WhenSucceeded()
    {
        // Arrange
        var handler = CreateHandler();
        var ip = IPAddress.Parse("127.0.0.1");

        // Act
        await handler.IsInternalNetworkAsync(args: new VKInternalNetworkArgs { RemoteIp = ip, InternalCidrs = ["127.0.0.1/32"] });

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
    public async Task IsInternalNetworkAsync_WhenIpv4MappedToIpv6_ShouldSucceed()
    {
        // Arrange
        var handler = CreateHandler();
        // IPv4-mapped IPv6 address for 127.0.0.1
        var ip = IPAddress.Parse("::ffff:127.0.0.1");

        // Act
        var result = await handler.IsInternalNetworkAsync(args: new VKInternalNetworkArgs { RemoteIp = ip, InternalCidrs = ["127.0.0.1/32"] });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Theory]
    [InlineData("192.168.1.1", "invalid")]
    [InlineData("192.168.1.1", "192.168.1.0")] // missing slash
    [InlineData("192.168.1.1", "192.168.1.0/33")] // invalid prefix
    public async Task IsInternalNetworkAsync_WhenInvalidCidr_ShouldFail(string ipStr, string cidr)
    {
        // Arrange
        var handler = CreateHandler();
        var ip = IPAddress.Parse(ipStr);

        // Act
        var result = await handler.IsInternalNetworkAsync(args: new VKInternalNetworkArgs { RemoteIp = ip, InternalCidrs = [cidr] });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    private InternalNetworkAuthorizationHandler CreateHandler()
    {
        return new InternalNetworkAuthorizationHandler(_ipProviderMock.Object, _options, _networkOptions, _loggerMock.Object);
    }

    private static ClaimsPrincipal CreateUser(string? role = null)
    {
        var identity = new ClaimsIdentity("Test");
        if (role is not null)
        {
            identity.AddClaim(new Claim(VKAuthorizationClaimTypes.Role, role));
        }
        identity.AddClaim(new Claim(ClaimTypes.Name, "TestUser"));
        return new ClaimsPrincipal(identity);
    }
}

