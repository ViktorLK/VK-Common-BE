using System.Collections.Generic;
using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.Common;

public sealed class VKEndpointAuthorizationInfoTests
{
    [Fact]
    public void EndpointAuthorizationInfo_ShouldInitializeCorrectly()
    {
        // Act
        var info = new VKEndpointAuthorizationInfo
        {
            EndpointName = "MyEndpoint",
            Permissions = ["Read", "Write"],
            Roles = ["Admin"],
            MinimumRank = "Senior",
            RequiresInternalNetwork = true,
            RequiresWorkingHours = false,
            AdditionalMetadata = new Dictionary<string, object?> { ["Custom"] = "Value" }
        };

        // Assert
        info.EndpointName.Should().Be("MyEndpoint");
        info.Permissions.Should().BeEquivalentTo("Read", "Write");
        info.Roles.Should().BeEquivalentTo("Admin");
        info.MinimumRank.Should().Be("Senior");
        info.RequiresInternalNetwork.Should().BeTrue();
        info.RequiresWorkingHours.Should().BeFalse();
        info.AdditionalMetadata["Custom"].Should().Be("Value");
    }
}
