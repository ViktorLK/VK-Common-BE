using System.Linq;
using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.DynamicPolicies;

public sealed class VKDynamicAuthorizeAttributeTests
{
    [Fact]
    public void DynamicAuthorizeAttribute_ShouldInitializeCorrectly()
    {
        // Arrange
        const string attribute = "Age";
        const string op = ">";
        const int value = 18;

        // Act
        var attr = new VKDynamicAuthorizeAttribute(attribute, op, value);

        // Assert
        attr.Attribute.Should().Be(attribute);
        attr.Operator.Should().Be(op);
        attr.Value.Should().Be(value);

        var requirements = attr.GetRequirements().ToList();
        requirements.Should().ContainSingle();
        var req = requirements[0] as VKDynamicRequirement;
        req.Should().NotBeNull();
        req!.Attribute.Should().Be(attribute);
        req.Operator.Should().Be(op);
        req.Value.Should().Be(value);
    }
}
