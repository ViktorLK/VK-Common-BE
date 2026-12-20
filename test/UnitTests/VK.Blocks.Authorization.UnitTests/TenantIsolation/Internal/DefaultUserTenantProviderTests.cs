using System.Security.Claims;
using FluentAssertions;
using Microsoft.Extensions.Options;
using VK.Blocks.Authorization.TenantIsolation.Internal;

namespace VK.Blocks.Authorization.UnitTests.TenantIsolation.Internal;

public sealed class DefaultUserTenantProviderTests
{
    [Fact]
    public void GetUserTenantId_WhenClaimPresent_ShouldReturnId()
    {
        // Arrange
        var tenantId = "tenant-123";
        var claimType = "tenant_id";
        var options = new VKTenantIsolationOptions { TenantClaimType = claimType };
        var provider = new DefaultUserTenantProvider(options, new VKAuthorizationOptions());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(claimType, tenantId)
        ]));

        // Act
        var result = provider.GetUserTenantId(user);

        // Assert
        result.Should().Be(tenantId);
    }

    [Fact]
    public void GetUserTenantId_WhenClaimMissing_ShouldReturnNull()
    {
        // Arrange
        var options = new VKTenantIsolationOptions { TenantClaimType = "tenant_id" };
        var provider = new DefaultUserTenantProvider(options, new VKAuthorizationOptions());
        var user = new ClaimsPrincipal(new ClaimsIdentity());

        // Act
        var result = provider.GetUserTenantId(user);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public void GetUserTenantId_WhenOptionClaimTypeIsNull_ShouldFallbackToGlobalDefault()
    {
        // Arrange
        var options = new VKTenantIsolationOptions { TenantClaimType = null };
        var globalOptions = new VKAuthorizationOptions { TenantClaimType = "global_tenant" };
        var provider = new DefaultUserTenantProvider(options, globalOptions);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("global_tenant", "global-tenant-999")
        ]));

        // Act
        var result = provider.GetUserTenantId(user);

        // Assert
        result.Should().Be("global-tenant-999");
    }
}

