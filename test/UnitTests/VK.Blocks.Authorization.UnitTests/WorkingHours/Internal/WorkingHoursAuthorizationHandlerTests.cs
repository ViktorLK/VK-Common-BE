using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using VK.Blocks.Authorization.WorkingHours.Internal;
using VK.Blocks.Authorization;

namespace VK.Blocks.Authorization.UnitTests.WorkingHours.Internal;

public sealed class WorkingHoursAuthorizationHandlerTests
{
    private readonly Mock<IVKWorkingHoursProvider> _workingHoursProviderMock;
    private readonly Mock<TimeProvider> _timeProviderMock;
    private readonly Mock<ILogger<WorkingHoursAuthorizationHandler>> _loggerMock;
    private readonly VKAuthorizationOptions _options;
    private readonly VKWorkingHoursOptions _workingHoursOptions;

    public WorkingHoursAuthorizationHandlerTests()
    {
        _workingHoursProviderMock = new Mock<IVKWorkingHoursProvider>();
        _timeProviderMock = new Mock<TimeProvider>();
        _loggerMock = new Mock<ILogger<WorkingHoursAuthorizationHandler>>();
        _options = new VKAuthorizationOptions
        {
            SuperAdminRole = "SuperAdmin",
            RoleClaimType = VKAuthorizationClaimTypes.Role
        };
        _workingHoursOptions = new VKWorkingHoursOptions { Enabled = true };
        _loggerMock.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    [Fact]
    public async Task HandleRequirementAsync_WhenSuperAdmin_ShouldBypass()
    {
        // Arrange
        var handler = CreateHandler();
        var requirement = new VKWorkingHoursRequirement(new TimeOnly(9, 0), new TimeOnly(17, 0));
        var user = CreateUser("SuperAdmin");
        var context = new AuthorizationHandlerContext([requirement], user, null);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
        _workingHoursProviderMock.Verify(p => p.GetWorkingHoursAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task IsWithinWorkingHoursAsync_WhenWithinRange_ShouldReturnTrue()
    {
        // Arrange
        var start = new TimeOnly(9, 0);
        var end = new TimeOnly(17, 0);
        var currentTime = new DateTimeOffset(2024, 1, 1, 10, 0, 0, TimeSpan.Zero);
        SetupTime(currentTime);

        var handler = CreateHandler();
        var user = CreateUser();

        // Act
        var result = await handler.IsWithinWorkingHoursAsync(user, new VKWorkingHoursArgs { WorkStart = start, WorkEnd = end });

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    private void SetupTime(DateTimeOffset now)
    {
        _timeProviderMock.Setup(x => x.GetUtcNow()).Returns(now);
        _timeProviderMock.Setup(x => x.LocalTimeZone).Returns(TimeZoneInfo.Utc);
    }

    private WorkingHoursAuthorizationHandler CreateHandler()
    {
        return new WorkingHoursAuthorizationHandler(
            _timeProviderMock.Object,
            _workingHoursProviderMock.Object,
            _options,
            _workingHoursOptions,
            _loggerMock.Object);
    }

    private static ClaimsPrincipal CreateUser(string? role = null)
    {
        var identity = new ClaimsIdentity("Test");
        if (role is not null)
        {
            identity.AddClaim(new Claim(VKAuthorizationClaimTypes.Role, role));
        }
        return new ClaimsPrincipal(identity);
    }
}

