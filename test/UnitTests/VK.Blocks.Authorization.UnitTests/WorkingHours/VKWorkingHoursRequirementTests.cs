using System;
using FluentAssertions;

namespace VK.Blocks.Authorization.UnitTests.WorkingHours;

public sealed class VKWorkingHoursRequirementTests
{
    [Fact]
    public void WorkingHoursRequirement_ShouldHaveCorrectDefaultError()
    {
        var requirement = new VKWorkingHoursRequirement(new TimeOnly(9, 0), new TimeOnly(18, 0));
        requirement.DefaultError.Should().Be(VKAuthorizationErrors.OutOfWorkingHours);
    }
}
