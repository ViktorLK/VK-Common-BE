using FluentAssertions;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.DependencyInjection.Internal;

public sealed class AuthorizationOptionsTests
{
    [Fact]
    public void Constructor_ShouldInitializeWithDefaultValues()
    {
        // Act
        var options = new VKAuthorizationOptions();
        var defaults = new VKAuthorizationOptions();

        // Assert
        options.Enabled.Should().BeTrue();
        defaults.RoleClaimType.Should().Be(VKAuthorizationClaimTypes.Role);
        defaults.SuperAdminRole.Should().Be(VKBlocksConstants.SuperAdminRole);
    }
}

