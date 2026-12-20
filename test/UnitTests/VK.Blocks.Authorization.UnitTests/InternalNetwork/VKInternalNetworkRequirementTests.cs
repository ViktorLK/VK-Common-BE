using System.Collections.Generic;
using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.InternalNetwork;

public sealed class VKInternalNetworkRequirementTests
{
    [Fact]
    public void InternalNetworkRequirement_ShouldHaveCorrectDefaultError()
    {
        var requirement = new VKInternalNetworkRequirement(new List<string> { "127.0.0.1/32" });
        requirement.DefaultError.Should().Be(VKAuthorizationErrors.InternalNetworkDenied);
    }
}
