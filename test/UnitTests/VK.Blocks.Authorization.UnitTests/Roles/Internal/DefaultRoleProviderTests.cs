using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Options;
using VK.Blocks.Authorization.Roles.Internal;

namespace VK.Blocks.Authorization.UnitTests.Roles.Internal;

public sealed class DefaultRoleProviderTests
{
    private readonly VKRoleOptions _options = new() { RoleClaimType = "role" };

    [Fact]
    public async Task IsInRoleAsync_WhenUnauthenticated_ReturnsFalse()
    {
        // Arrange
        var provider = new DefaultRoleProvider(_options, new VKAuthorizationOptions());
        var user = new ClaimsPrincipal(new ClaimsIdentity());

        // Act
        var result = await provider.IsInRoleAsync(user, "Admin");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    [Fact]
    public async Task IsInRoleAsync_WhenHasClaim_ReturnsTrue()
    {
        // Arrange
        var provider = new DefaultRoleProvider(_options, new VKAuthorizationOptions());
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "Admin")], "Test"));

        // Act
        var result = await provider.IsInRoleAsync(user, "Admin");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task IsInRoleAsync_WhenIsInRoleFallback_ReturnsTrue()
    {
        // Arrange
        var provider = new DefaultRoleProvider(_options, new VKAuthorizationOptions());
        // Use standard Role claim which user.IsInRole typically looks for
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "User")], "Test"));

        // Act
        var result = await provider.IsInRoleAsync(user, "User");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task IsInRoleAsync_WhenNoMatch_ReturnsFalse()
    {
        // Arrange
        var provider = new DefaultRoleProvider(_options, new VKAuthorizationOptions());
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "Guest")], "Test"));

        // Act
        var result = await provider.IsInRoleAsync(user, "Admin");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    [Fact]
    public async Task IsInRoleAsync_WhenOptionClaimTypeIsNull_ShouldFallbackToGlobalDefault()
    {
        // Arrange
        var options = new VKRoleOptions { RoleClaimType = null };
        var globalOptions = new VKAuthorizationOptions { RoleClaimType = "global_role" };
        var provider = new DefaultRoleProvider(options, globalOptions);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("global_role", "Admin")], "Test"));

        // Act
        var result = await provider.IsInRoleAsync(user, "Admin");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }
}

