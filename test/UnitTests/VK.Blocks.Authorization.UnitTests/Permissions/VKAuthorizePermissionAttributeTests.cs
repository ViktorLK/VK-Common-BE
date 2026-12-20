using System.Linq;
using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.Permissions;

public sealed class VKAuthorizePermissionAttributeTests
{
    [Fact]
    public void AuthorizePermissionAttribute_ShouldInitializeCorrectly()
    {
        // Arrange
        const string VKPermission = "Read";

        // Act
        var attr = new VKAuthorizePermissionAttribute(VKPermission)
        {
            Mode = VKPermissionEvaluationMode.Any
        };

        // Assert
        attr.Permissions.Should().ContainSingle().And.Contain(VKPermission);
        attr.Mode.Should().Be(VKPermissionEvaluationMode.Any);

        var requirements = attr.GetRequirements().ToList();
        requirements.Should().ContainSingle();
        var req = requirements[0] as VKPermissionRequirement;
        req.Should().NotBeNull();
        req!.Permissions.Should().Contain(VKPermission);
        req.Mode.Should().Be(VKPermissionEvaluationMode.Any);
    }
}
