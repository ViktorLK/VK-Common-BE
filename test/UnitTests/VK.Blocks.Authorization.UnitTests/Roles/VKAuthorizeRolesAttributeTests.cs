using System.Linq;
using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.Roles;

public sealed class VKAuthorizeRolesAttributeTests
{
    [Fact]
    public void AuthorizeRolesAttribute_ShouldInitializeCorrectly()
    {
        // Arrange
        string[] roles = ["Admin", "SuperUser"];

        // Act
        var attr = new VKAuthorizeRolesAttribute(roles);

        // Assert
        attr.RequiredRoles.Should().BeEquivalentTo(roles);

        var requirements = attr.GetRequirements().ToList();
        requirements.Should().ContainSingle();
        var req = requirements[0] as VKRoleRequirement;
        req.Should().NotBeNull();
        req!.Roles.Should().BeEquivalentTo(roles);
    }
}
