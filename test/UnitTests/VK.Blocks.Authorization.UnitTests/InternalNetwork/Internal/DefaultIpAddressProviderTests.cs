using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using VK.Blocks.Authorization.InternalNetwork.Internal;

namespace VK.Blocks.Authorization.UnitTests.InternalNetwork.Internal;

public sealed class DefaultIpAddressProviderTests
{
    [Fact]
    public void GetRemoteIpAddress_WhenHttpContextPresent_ReturnsIp()
    {
        // Arrange
        var accessor = Substitute.For<IHttpContextAccessor>();
        var context = Substitute.For<HttpContext>();
        var connection = Substitute.For<ConnectionInfo>();

        connection.RemoteIpAddress.Returns(IPAddress.Loopback);
        context.Connection.Returns(connection);
        accessor.HttpContext.Returns(context);

        var provider = new DefaultIpAddressProvider(accessor);

        // Act
        var result = provider.GetRemoteIpAddress();

        // Assert
        result.Should().Be(IPAddress.Loopback);
    }

    [Fact]
    public void GetRemoteIpAddress_WhenHttpContextNull_ReturnsNull()
    {
        // Arrange
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns((HttpContext)null!);
        var provider = new DefaultIpAddressProvider(accessor);

        // Act
        var result = provider.GetRemoteIpAddress();

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public void GetRemoteIpAddress_WhenConnectionNull_ReturnsNull()
    {
        // Arrange
        var accessor = Substitute.For<IHttpContextAccessor>();
        var context = Substitute.For<HttpContext>();
        context.Connection.Returns((ConnectionInfo)null!);
        accessor.HttpContext.Returns(context);
        var provider = new DefaultIpAddressProvider(accessor);

        // Act
        var result = provider.GetRemoteIpAddress();

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public void GetRemoteIpAddress_WhenRemoteIpNull_ReturnsNull()
    {
        // Arrange
        var accessor = Substitute.For<IHttpContextAccessor>();
        var context = Substitute.For<HttpContext>();
        var connection = Substitute.For<ConnectionInfo>();
        connection.RemoteIpAddress.Returns((IPAddress)null!);
        context.Connection.Returns(connection);
        accessor.HttpContext.Returns(context);
        var provider = new DefaultIpAddressProvider(accessor);

        // Act
        var result = provider.GetRemoteIpAddress();

        // Assert
        result.Should().BeNull();
    }
}
