using System.Linq;
using FluentAssertions;
using VK.Blocks.Authorization.Generated;

namespace VK.Blocks.Authorization.UnitTests.MinimumRank;

public sealed class VKRequireEmployeeRankAttributeTests
{
    [Fact]
    public void RequireEmployeeRankAttribute_ShouldInitializeCorrectly()
    {
        // Act
        var attr = new VKRequireEmployeeRankAttribute(VKEmployeeRank.Senior);

        // Assert
        var requirements = attr.GetRequirements().ToList();
        requirements.Should().ContainSingle();
        var req = requirements[0] as VKMinimumRankRequirement;
        req.Should().NotBeNull();
        req!.MinimumRankValue.Should().Be((int)VKEmployeeRank.Senior);
    }
}
