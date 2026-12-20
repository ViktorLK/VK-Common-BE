using System.Diagnostics;
using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Observability;

namespace VK.Blocks.Observability.UnitTests.Extensions;

public sealed class ActivityExtensionsTests
{
    [Fact]
    public void RecordResult_WhenSuccess_ShouldAddSuccessTag()
    {
        // Arrange
        using var activity = new Activity("TestActivity").Start();
        var result = VKResult.Success();

        // Act
        activity.RecordResult(result);

        // Assert
        activity.TagObjects.Should().Contain(t => t.Key == FieldNames.ResultSuccess && (bool)t.Value! == true);
    }

    [Fact]
    public void RecordResult_WhenFailure_ShouldAddFailureTagsAndEvent()
    {
        // Arrange
        using var activity = new Activity("TestActivity").Start();
        // Core VKResult.Failure uses VKError objects. Correct syntax: VKResult.Failure(error)
        var error = new VKError("ERR001", "Test VKError", VKErrorType.Failure);
        var result = VKResult.Failure(error);

        // Act
        activity.RecordResult(result);

        // Assert
        activity.TagObjects.Should().Contain(t => t.Key == FieldNames.ResultSuccess && (bool)t.Value! == false);
        activity.TagObjects.Should().Contain(t => t.Key == FieldNames.ResultCode && (string)t.Value! == "ERR001");
        activity.Status.Should().Be(ActivityStatusCode.Error);
        activity.Events.Should().Contain(e => e.Name == FieldNames.ResultFailure);
    }

    [Fact]
    public void SetTenantId_WhenValid_ShouldAddTag()
    {
        // Arrange
        using var activity = new Activity("TestActivity").Start();
        var tenantId = "tenant-123";

        // Act
        activity.SetTenantId(tenantId);

        // Assert
        activity.TagObjects.Should().Contain(t => t.Key == FieldNames.TenantId && (string)t.Value! == tenantId);
    }

    [Fact]
    public void SetUserId_WhenValid_ShouldAddTag()
    {
        // Arrange
        using var activity = new Activity("TestActivity").Start();
        var userId = "user-123";

        // Act
        activity.SetUserId(userId);

        // Assert
        activity.TagObjects.Should().Contain(t => t.Key == FieldNames.UserId && (string)t.Value! == userId);
    }
}






