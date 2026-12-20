using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.Permissions;

public sealed class VKPermissionRequirementTests
{
    [Fact]
    public void PermissionRequirement_ShouldHaveCorrectDefaultError()
    {
        var requirement = new VKPermissionRequirement("Read");
        requirement.DefaultError.Should().Be(VKAuthorizationErrors.PermissionDenied);
    }
}
