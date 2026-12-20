using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.MinimumRank;

public sealed class VKMinimumRankRequirementTests
{
    [Fact]
    public void MinimumRankRequirement_ShouldHaveCorrectDefaultError()
    {
        var requirement = new VKMinimumRankRequirement(10, typeof(int));
        requirement.DefaultError.Should().Be(VKAuthorizationErrors.InsufficientRank);
    }
}
