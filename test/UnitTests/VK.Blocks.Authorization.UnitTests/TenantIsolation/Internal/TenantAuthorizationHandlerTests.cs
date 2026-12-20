using System;
using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using VK.Blocks.Authorization.TenantIsolation.Internal;
using VK.Blocks.Authorization;

namespace VK.Blocks.Authorization.UnitTests.TenantIsolation.Internal;

public sealed class TenantAuthorizationHandlerTests
{
    private readonly Mock<IVKUserTenantProvider> _tenantProviderMock;
    private readonly Mock<ILogger<TenantAuthorizationHandler>> _loggerMock;
    private readonly VKAuthorizationOptions _globalOptions;
    private readonly VKTenantIsolationOptions _tenantOptions;

    public TenantAuthorizationHandlerTests()
    {
        _tenantProviderMock = new Mock<IVKUserTenantProvider>();
        _loggerMock = new Mock<ILogger<TenantAuthorizationHandler>>();
        _globalOptions = new VKAuthorizationOptions
        {
            SuperAdminRole = "SuperAdmin",
            RoleClaimType = VKAuthorizationClaimTypes.Role
        };
        _tenantOptions = new VKTenantIsolationOptions { Enabled = true, StrictTenantIsolation = false };
        _loggerMock.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenUnauthenticated_ShouldReturnEarly()
    {
        // Arrange
        var handler = CreateHandler();
        var requirement = new VKTenantIsolationRequirement();
        var user = new ClaimsPrincipal(new ClaimsIdentity()); // Unauthenticated
        var context = new AuthorizationHandlerContext([requirement], user, "TargetTenant");

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleRequirementAsync_WithResource_ShouldEvaluateCorrectly()
    {
        // Arrange
        var handler = CreateHandler();
        var requirement = new VKTenantIsolationRequirement();
        var user = CreateUser(tenantId: "MyTenant");
        _tenantProviderMock.Setup(p => p.GetUserTenantId(user)).Returns("MyTenant");
        var context = new AuthorizationHandlerContext([requirement], user, "MyTenant");

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenResourceIsNotString_ShouldUseNullTargetTenant()
    {
        // Arrange
        var handler = CreateHandler();
        var requirement = new VKTenantIsolationRequirement();
        var user = CreateUser(tenantId: "MyTenant");
        _tenantProviderMock.Setup(p => p.GetUserTenantId(user)).Returns("MyTenant");
        var context = new AuthorizationHandlerContext([requirement], user, 12345); // Resource is int

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
        _tenantProviderMock.Verify(p => p.GetUserTenantId(user), Times.Once);
    }

    [Fact]
    public async Task HasSameTenantAsync_WhenSuperAdmin_AndNotStrict_ShouldSucceed()
    {
        // Arrange
        var handler = CreateHandler();
        var user = CreateUser("SuperAdmin");

        // Act
        var result = await handler.HasSameTenantAsync(user, new VKTenantIsolationArgs { TargetTenantId = "TargetTenant" });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task HasSameTenantAsync_WhenSuperAdmin_AndStrict_ShouldNotBypass()
    {
        // Arrange
        var tenantOptions = _tenantOptions with { StrictTenantIsolation = true };
        var handler = new TenantAuthorizationHandler(_tenantProviderMock.Object, _globalOptions, tenantOptions, _loggerMock.Object);

        var user = CreateUser("SuperAdmin");
        _tenantProviderMock.Setup(p => p.GetUserTenantId(user)).Returns("MyTenant");

        // Act
        var result = await handler.HasSameTenantAsync(user, new VKTenantIsolationArgs { TargetTenantId = "OtherTenant" });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    [Fact]
    public async Task HasSameTenantAsync_WhenUserTenantIdMissing_ShouldReturnFalse()
    {
        // Arrange
        var handler = CreateHandler();
        var user = CreateUser();
        _tenantProviderMock.Setup(p => p.GetUserTenantId(user)).Returns((string?)null);

        // Act
        var result = await handler.HasSameTenantAsync(user, new VKTenantIsolationArgs { TargetTenantId = "TargetTenant" });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Missing", StringComparison.OrdinalIgnoreCase)),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task HasSameTenantAsync_WhenTargetTenantIdNull_ShouldAllowBasedOnUserTenantOnly()
    {
        // Arrange
        var handler = CreateHandler();
        var user = CreateUser(tenantId: "MyTenant");
        _tenantProviderMock.Setup(p => p.GetUserTenantId(user)).Returns("MyTenant");

        // Act
        var result = await handler.HasSameTenantAsync(user, new VKTenantIsolationArgs { TargetTenantId = null });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task HasSameTenantAsync_WhenTenantMismatch_ShouldLogWarning()
    {
        // Arrange
        var handler = CreateHandler();
        var user = CreateUser(tenantId: "TenantA");
        _tenantProviderMock.Setup(p => p.GetUserTenantId(user)).Returns("TenantA");

        // Act
        var result = await handler.HasSameTenantAsync(user, new VKTenantIsolationArgs { TargetTenantId = "TenantB" });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("mismatch", StringComparison.OrdinalIgnoreCase)),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    private TenantAuthorizationHandler CreateHandler()
    {
        return new TenantAuthorizationHandler(
            _tenantProviderMock.Object,
            _globalOptions,
            _tenantOptions,
            _loggerMock.Object);
    }

    private static ClaimsPrincipal CreateUser(string? role = null, string? tenantId = null)
    {
        var identity = new ClaimsIdentity("Test");
        if (role is not null)
        {
            identity.AddClaim(new Claim(VKAuthorizationClaimTypes.Role, role));
        }
        if (tenantId is not null)
        {
            identity.AddClaim(new Claim(VKAuthorizationClaimTypes.TenantId, tenantId));
        }
        return new ClaimsPrincipal(identity);
    }
}

