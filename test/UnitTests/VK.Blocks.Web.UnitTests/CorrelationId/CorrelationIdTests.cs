using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.Web.CorrelationId.Internal;

namespace VK.Blocks.Web.UnitTests.CorrelationId;

public sealed class CorrelationIdTests : VKUnitTestBase
{
    [Fact]
    public void GetCorrelationId_WhenRequestHeaderPresent_ReturnsHeaderValue()
    {
        var provider = new DefaultCorrelationIdProvider();
        var options = new VKCorrelationIdOptions { Header = "X-Correlation-Id" };
        var ctx = new DefaultHttpContext();
        ctx.Request.Headers["X-Correlation-Id"] = "client-corr-123";

        var result = provider.GetCorrelationId(ctx, options);

        result.Should().Be("client-corr-123");
    }

    [Fact]
    public void GetCorrelationId_WhenNoHeaderAndActivityActive_UsesTraceId()
    {
        var provider = new DefaultCorrelationIdProvider();
        var options = new VKCorrelationIdOptions { UseTraceIdIfAvailable = true };
        var ctx = new DefaultHttpContext();

        using var activity = new Activity("test-corr");
        activity.Start();

        var result = provider.GetCorrelationId(ctx, options);

        result.Should().Be(activity.TraceId.ToHexString());
    }

    [Fact]
    public void GetCorrelationId_WhenNoHeaderAndTraceDisabled_GeneratesValidGuid()
    {
        var provider = new DefaultCorrelationIdProvider();
        var options = new VKCorrelationIdOptions { UseTraceIdIfAvailable = false };
        var ctx = new DefaultHttpContext();

        var result = provider.GetCorrelationId(ctx, options);

        Guid.TryParse(result, out _).Should().BeTrue();
    }

    [Fact]
    public async Task Middleware_WhenHeaderMissingAndIncludeInResponseTrue_AssignsHeaderAndInvokesNext()
    {
        var nextCalled = false;
        var providerMock = new Mock<IVKCorrelationIdProvider>();
        providerMock.Setup(p => p.GetCorrelationId(It.IsAny<HttpContext>(), It.IsAny<VKCorrelationIdOptions>()))
            .Returns("generated-corr-999");

        var options = new VKCorrelationIdOptions { Header = "X-Correlation-Id", IncludeInResponse = true };
        var loggerMock = new Mock<ILogger<CorrelationIdMiddleware>>();
        var middleware = new CorrelationIdMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, providerMock.Object, options);

        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Request.Path = "/api/ping";

        await middleware.InvokeAsync(ctx, loggerMock.Object);

        nextCalled.Should().BeTrue();
        ctx.Response.Headers["X-Correlation-Id"].ToString().Should().Be("generated-corr-999");
    }

    [Fact]
    public async Task Middleware_WhenIncludeInResponseFalse_DoesNotAddResponseHeader()
    {
        var providerMock = new Mock<IVKCorrelationIdProvider>();
        providerMock.Setup(p => p.GetCorrelationId(It.IsAny<HttpContext>(), It.IsAny<VKCorrelationIdOptions>()))
            .Returns("client-id");

        var options = new VKCorrelationIdOptions { Header = "X-Correlation-Id", IncludeInResponse = false };
        var loggerMock = new Mock<ILogger<CorrelationIdMiddleware>>();
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask, providerMock.Object, options);

        var ctx = new DefaultHttpContext();
        ctx.Request.Headers["X-Correlation-Id"] = "client-id";

        await middleware.InvokeAsync(ctx, loggerMock.Object);

        ctx.Response.Headers.ContainsKey("X-Correlation-Id").Should().BeFalse();
    }
}
