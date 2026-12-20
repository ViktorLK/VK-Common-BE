using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.TenantIsolation;

public sealed class VKTenantIsolationRequirementTests
{
    [Fact]
    public void SameTenantRequirement_ShouldHaveCorrectDefaultError()
    {
        var requirement = new VKTenantIsolationRequirement();
        requirement.DefaultError.Should().Be(VKAuthorizationErrors.TenantMismatch);
    }
}
