using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.Roles;

public sealed class VKRoleRequirementTests
{
    [Fact]
    public void RoleRequirement_ShouldHaveCorrectDefaultError()
    {
        var requirement = new VKRoleRequirement("Admin");
        requirement.DefaultError.Should().Be(VKAuthorizationErrors.RoleDenied);
    }
}
