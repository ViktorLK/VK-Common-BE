using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.Web;
using VK.Blocks.MultiTenancy.Web.Resolution.Internal;
using Xunit;

namespace VK.Blocks.MultiTenancy.UnitTests;

public sealed class TenantResolutionMiddlewareTests
{
    private readonly Mock<IVKTenantResolutionPipeline> _pipelineMock;
    private readonly Mock<ILogger<TenantResolutionMiddleware>> _loggerMock;
    private VKMultiTenancyOptions _options;
    private readonly RequestDelegate _next;
    private bool _nextCalled;

    public TenantResolutionMiddlewareTests()
    {
        _pipelineMock = new Mock<IVKTenantResolutionPipeline>();
        _loggerMock = new Mock<ILogger<TenantResolutionMiddleware>>();
        _options = new VKMultiTenancyOptions { RequireTenant = true, EnabledResolvers = [] };

        _next = _ =>
        {
            _nextCalled = true;
            return Task.CompletedTask;
        };
    }

    [Fact]
    public async Task InvokeAsync_ShouldBeginScopeAndCallNext_WhenResolutionSucceeds()
    {
        // Arrange
        var context = new DefaultHttpContext();
        var ambientAccessorMock = new Mock<IVKAmbientContextAccessor>();
        ambientAccessorMock.Setup(a => a.BeginScope(It.IsAny<IVKTenantCoordinate>())).Returns(Mock.Of<IDisposable>());

        var validTenantId = Guid.NewGuid().ToString();
        _pipelineMock.Setup(p => p.ResolveAsync(context, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(validTenantId));

        var middleware = new TenantResolutionMiddleware(_next, _loggerMock.Object, _options);

        // Act
        await middleware.InvokeAsync(context, ambientAccessorMock.Object, _pipelineMock.Object);

        // Assert
        ambientAccessorMock.Verify(
            a => a.BeginScope(It.Is<IVKTenantCoordinate>(t => t.TenantId == VKTenantId.Parse(validTenantId, null))),
            Times.Once);
        _nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn401_WhenResolutionFailsAndEnforceTenancyIsTrue()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var ambientAccessorMock = new Mock<IVKAmbientContextAccessor>();
        _options = _options with { RequireTenant = true };
        _pipelineMock.Setup(p => p.ResolveAsync(context, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(VKMultiTenancyErrors.TenantNotFound));

        var middleware = new TenantResolutionMiddleware(_next, _loggerMock.Object, _options);

        // Act
        await middleware.InvokeAsync(context, ambientAccessorMock.Object, _pipelineMock.Object);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
        _nextCalled.Should().BeFalse();

        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var responseBody = await reader.ReadToEndAsync();
        var problemDetails = JsonSerializer.Deserialize<VKProblemDetails>(responseBody, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        problemDetails.Should().NotBeNull();
        problemDetails!.ErrorCode.Should().Be(VKMultiTenancyErrors.TenantNotFound.Code);
    }

    [Fact]
    public async Task InvokeAsync_ShouldCallNext_WhenResolutionFailsAndEnforceTenancyIsFalse()
    {
        // Arrange
        var context = new DefaultHttpContext();
        var ambientAccessorMock = new Mock<IVKAmbientContextAccessor>();
        _options = _options with { RequireTenant = false };
        _pipelineMock.Setup(p => p.ResolveAsync(context, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(VKMultiTenancyErrors.TenantNotFound));

        var middleware = new TenantResolutionMiddleware(_next, _loggerMock.Object, _options);

        // Act
        await middleware.InvokeAsync(context, ambientAccessorMock.Object, _pipelineMock.Object);

        // Assert
        _nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn400_WhenTenantIdIsInvalidAndEnforceTenancyIsTrue()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var ambientAccessorMock = new Mock<IVKAmbientContextAccessor>();
        _options = _options with { RequireTenant = true };
        _pipelineMock.Setup(p => p.ResolveAsync(context, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success("invalid@tenant"));

        var middleware = new TenantResolutionMiddleware(_next, _loggerMock.Object, _options);

        // Act
        await middleware.InvokeAsync(context, ambientAccessorMock.Object, _pipelineMock.Object);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        _nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn400_WhenTenantIdIsTooLongAndEnforceTenancyIsTrue()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var ambientAccessorMock = new Mock<IVKAmbientContextAccessor>();
        _options = _options with { RequireTenant = true };
        _pipelineMock.Setup(p => p.ResolveAsync(context, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new string('a', 65)));

        var middleware = new TenantResolutionMiddleware(_next, _loggerMock.Object, _options);

        // Act
        await middleware.InvokeAsync(context, ambientAccessorMock.Object, _pipelineMock.Object);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        _nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task InvokeAsync_ShouldReturn400_WhenErrorTypeIsValidation()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var ambientAccessorMock = new Mock<IVKAmbientContextAccessor>();
        _options = _options with { RequireTenant = true };

        var validationError = new VKError("TEST", "Validation error", VKErrorType.Validation);
        _pipelineMock.Setup(p => p.ResolveAsync(context, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<string>(validationError));

        var middleware = new TenantResolutionMiddleware(_next, _loggerMock.Object, _options);

        // Act
        await middleware.InvokeAsync(context, ambientAccessorMock.Object, _pipelineMock.Object);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }
}

/// <summary>
/// Support type for test deserialization since the primary contract is not in the building block's scope
/// or was refactored to standard ProblemDetails.
/// </summary>
internal sealed class VKProblemDetails : ProblemDetails
{
    [JsonPropertyName("code")]
    public string? ErrorCode { get; set; }
}
