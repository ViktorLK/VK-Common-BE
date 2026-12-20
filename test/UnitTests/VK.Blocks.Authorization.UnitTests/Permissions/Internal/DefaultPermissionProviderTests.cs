using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Options;
using VK.Blocks.Authorization.Permissions.Internal;

namespace VK.Blocks.Authorization.UnitTests.Permissions.Internal;

public sealed class DefaultPermissionProviderTests
{
    [Fact]
    public async Task HasPermissionAsync_WhenClaimPresent_ShouldReturnTrue()
    {
        // Arrange
        var claimType = "perm";
        var permission = "User.Read";
        var options = new VKPermissionOptions { PermissionClaimType = claimType };
        var provider = new DefaultPermissionProvider(options);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(claimType, permission)
        ], "TestAuth"));

        // Act
        var result = await provider.HasPermissionAsync(user, permission);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task HasPermissionAsync_WhenUserNotAuthenticated_ReturnsFalse()
    {
        // Arrange
        var options = new VKPermissionOptions();
        var provider = new DefaultPermissionProvider(options);
        var user = new ClaimsPrincipal(new ClaimsIdentity()); // No auth type = not authenticated

        // Act
        var result = await provider.HasPermissionAsync(user, "User.Read");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    [Fact]
    public async Task HasPermissionAsync_WhenClaimMissing_ReturnsFalse()
    {
        // Arrange
        var options = new VKPermissionOptions();
        var provider = new DefaultPermissionProvider(options);
        var user = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim("Other", "Value")
        ], "TestAuth"));

        // Act
        var result = await provider.HasPermissionAsync(user, "User.Read");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }
}
