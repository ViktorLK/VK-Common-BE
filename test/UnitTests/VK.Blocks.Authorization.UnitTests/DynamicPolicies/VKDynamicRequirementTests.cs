using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.DynamicPolicies;

public sealed class VKDynamicRequirementTests
{
    [Fact]
    public void DynamicRequirement_ShouldHaveCorrectDefaultError()
    {
        var requirement = new VKDynamicRequirement { Name = "Test", Attribute = "Attr", Operator = "Op" };
        requirement.DefaultError.Should().Be(VKAuthorizationErrors.DynamicPoliciesFailed);
    }
}
