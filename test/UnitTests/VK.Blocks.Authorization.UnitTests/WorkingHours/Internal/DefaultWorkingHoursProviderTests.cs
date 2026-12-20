using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Options;
using VK.Blocks.Authorization.WorkingHours.Internal;

namespace VK.Blocks.Authorization.UnitTests.WorkingHours.Internal;

public sealed class DefaultWorkingHoursProviderTests
{
    [Fact]
    public async Task GetWorkingHoursAsync_ShouldReturnValuesFromOptions()
    {
        // Arrange
        var start = new TimeOnly(9, 30);
        var end = new TimeOnly(18, 30);
        var options = new VKWorkingHoursOptions
        {
            WorkStart = start,
            WorkEnd = end
        };
        var provider = new DefaultWorkingHoursProvider(options);

        // Act
        var result = await provider.GetWorkingHoursAsync(null!);

        // Assert
        result.Should().NotBeNull();
        result!.Value.Start.Should().Be(start);
        result!.Value.End.Should().Be(end);
    }
}
