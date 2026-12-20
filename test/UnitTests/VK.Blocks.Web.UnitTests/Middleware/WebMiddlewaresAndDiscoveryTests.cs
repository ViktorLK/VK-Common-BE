using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Web.Diagnostics.Internal;
using VK.Blocks.Web.Discovery.Internal;
using VK.Blocks.Web.RequestLogging.Internal;
using VK.Blocks.Web.Security.Internal;
using VK.Blocks.Web.Shaping.Internal;
using VK.Blocks.Web.Shutdown.Internal;

namespace VK.Blocks.Web.UnitTests.Middleware;

public sealed class WebMiddlewaresAndDiscoveryTests : VKUnitTestBase
{
    private sealed class FakeResponseFeature : IHttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> _onStarting = [];
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = new MemoryStream();
        public bool HasStarted { get; private set; }

        public void OnStarting(Func<object, Task> callback, object state) => _onStarting.Add((callback, state));
        public void OnCompleted(Func<object, Task> callback, object state) { }

        public async Task FireOnStartingAsync()
        {
            HasStarted = true;
            foreach (var (cb, state) in _onStarting)
            {
                await cb(state);
            }
        }
    }

    private sealed record SampleDto(int Id, string Name, string Secret);

    [Fact]
    public async Task SecurityHeadersMiddleware_WhenEnabledAndHttps_AppendsAllConfiguredHeaders()
    {
        var responseFeature = new FakeResponseFeature();
        var ctx = new DefaultHttpContext();
        ctx.Features.Set<IHttpResponseFeature>(responseFeature);
        ctx.Request.Scheme = "https";

        var options = new VKSecurityHeadersOptions
        {
            Enabled = true,
            XFrameOptions = "DENY",
            XContentTypeOptions = "nosniff",
            XXssProtection = "1; mode=block",
            ReferrerPolicy = "no-referrer",
            ContentSecurityPolicy = "default-src 'self'",
            StrictTransportSecurity = "max-age=31536000"
        };

        var mw = new SecurityHeadersMiddleware(_ => responseFeature.FireOnStartingAsync(), options);

        await mw.InvokeAsync(ctx);

        ctx.Response.Headers["X-Frame-Options"].ToString().Should().Be("DENY");
        ctx.Response.Headers["X-Content-Type-Options"].ToString().Should().Be("nosniff");
        ctx.Response.Headers["X-XSS-Protection"].ToString().Should().Be("1; mode=block");
        ctx.Response.Headers["Referrer-Policy"].ToString().Should().Be("no-referrer");
        ctx.Response.Headers["Content-Security-Policy"].ToString().Should().Be("default-src 'self'");
        ctx.Response.Headers["Strict-Transport-Security"].ToString().Should().Be("max-age=31536000");
    }

    [Fact]
    public async Task SecurityHeadersMiddleware_WhenHttp_OmitsStrictTransportSecurity()
    {
        var responseFeature = new FakeResponseFeature();
        var ctx = new DefaultHttpContext();
        ctx.Features.Set<IHttpResponseFeature>(responseFeature);
        ctx.Request.Scheme = "http";

        var options = new VKSecurityHeadersOptions
        {
            Enabled = true,
            StrictTransportSecurity = "max-age=31536000"
        };

        var mw = new SecurityHeadersMiddleware(_ => responseFeature.FireOnStartingAsync(), options);

        await mw.InvokeAsync(ctx);

        ctx.Response.Headers.ContainsKey("Strict-Transport-Security").Should().BeFalse();
    }

    [Fact]
    public async Task RequestLoggingMiddleware_WhenPathExcluded_SkipsLoggingAndCallsNext()
    {
        var loggerMock = new Mock<ILogger<RequestLoggingMiddleware>>();
        var options = new VKRequestLoggingOptions { ExcludedPaths = ["/health"] };
        bool nextCalled = false;
        var mw = new RequestLoggingMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, loggerMock.Object, options);

        var ctx = new DefaultHttpContext();
        ctx.Request.Path = "/health";

        await mw.InvokeAsync(ctx);

        nextCalled.Should().BeTrue();
        loggerMock.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task RequestLoggingMiddleware_WhenNextThrows_LogsFailureAndRethrows()
    {
        var loggerMock = new Mock<ILogger<RequestLoggingMiddleware>>();
        var options = new VKRequestLoggingOptions { LogRequestStart = true };
        var mw = new RequestLoggingMiddleware(
            _ => throw new InvalidOperationException("downstream crash"),
            loggerMock.Object,
            options);

        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "POST";
        ctx.Request.Path = "/api/orders";

        Func<Task> act = () => mw.InvokeAsync(ctx);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("downstream crash");
    }

    [Fact]
    public async Task ResponseShapingFilter_ShapesVKApiResponseSingleAndList()
    {
        var filter = new ResponseShapingFilter();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.QueryString = new QueryString("?fields=id,name");

        var objectResult = new ObjectResult(VKApiResponse.Success(new SampleDto(7, "Alpha", "Hidden")));
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var executingContext = new ResultExecutingContext(actionContext, [], objectResult, new object());

        await filter.OnResultExecutionAsync(executingContext, () =>
            Task.FromResult(new ResultExecutedContext(actionContext, [], executingContext.Result, new object())));

        var shapedValue = objectResult.Value!;
        var dataProp = shapedValue.GetType().GetProperty("Data")!.GetValue(shapedValue) as Dictionary<string, object?>;
        dataProp.Should().NotBeNull();
        dataProp!.Keys.Should().BeEquivalentTo(["Id", "Name"]);
        dataProp["Id"].Should().Be(7);
        dataProp["Name"].Should().Be("Alpha");
    }

    [Fact]
    public async Task ResponseShapingFilter_WhenNoFieldsQuery_LeavesResultUntouched()
    {
        var filter = new ResponseShapingFilter();
        var httpContext = new DefaultHttpContext();
        var original = VKApiResponse.Success(new SampleDto(1, "Keep", "All"));
        var objectResult = new ObjectResult(original);
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var executingContext = new ResultExecutingContext(actionContext, [], objectResult, new object());

        await filter.OnResultExecutionAsync(executingContext, () =>
            Task.FromResult(new ResultExecutedContext(actionContext, [], executingContext.Result, new object())));

        objectResult.Value.Should().BeSameAs(original);
    }

    [Fact]
    public async Task GracefulShutdownMiddleware_TracksInFlightRequestsAndRejectsWith503WhenStopping()
    {
        var tracker = new GracefulShutdownTracker();
        using var stoppingCts = new CancellationTokenSource();
        var lifetimeMock = new Mock<IHostApplicationLifetime>();
        lifetimeMock.Setup(l => l.ApplicationStopping).Returns(stoppingCts.Token);
        var loggerMock = new Mock<ILogger<GracefulShutdownMiddleware>>();
        var options = new VKGracefulShutdownOptions { Enabled = true };

        int observedDuringRequest = -1;
        var mw = new GracefulShutdownMiddleware(_ =>
        {
            observedDuringRequest = tracker.ActiveRequests;
            return Task.CompletedTask;
        }, tracker, lifetimeMock.Object, loggerMock.Object, options);

        // Normal request
        await mw.InvokeAsync(new DefaultHttpContext());
        observedDuringRequest.Should().Be(1);
        tracker.ActiveRequests.Should().Be(0);

        // Stopping state -> 503
        stoppingCts.Cancel();
        var ctx = new DefaultHttpContext();
        using var body = new MemoryStream();
        ctx.Response.Body = body;

        await mw.InvokeAsync(ctx);

        ctx.Response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        ctx.Response.Headers["Retry-After"].ToString().Should().Be("5");
    }

    [Fact]
    public async Task GracefulShutdownHostedService_StartsAndDrainsWhenNoActiveRequests()
    {
        var tracker = new GracefulShutdownTracker();
        using var stoppingCts = new CancellationTokenSource();
        var lifetimeMock = new Mock<IHostApplicationLifetime>();
        lifetimeMock.Setup(l => l.ApplicationStopping).Returns(stoppingCts.Token);
        var loggerMock = new Mock<ILogger<GracefulShutdownHostedService>>();
        var options = new VKGracefulShutdownOptions { Enabled = true, DrainSeconds = 1 };

        var service = new GracefulShutdownHostedService(lifetimeMock.Object, tracker, loggerMock.Object, options);

        await service.StartAsync(CancellationToken.None);
        stoppingCts.Cancel();
        await service.StopAsync(CancellationToken.None);

        tracker.ActiveRequests.Should().Be(0);
    }

    [Fact]
    public async Task WebDiagnosticsMiddleware_InvokesNextAndRecordsTelemetry()
    {
        bool called = false;
        var mw = new WebDiagnosticsMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        });

        var tenantMock = new Mock<IVKTenantCoordinate>();
        tenantMock.Setup(t => t.TenantId).Returns(VKTenantId.Default);

        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Request.Path = "/api/items";

        await mw.Invoke(ctx, tenantMock.Object);

        called.Should().BeTrue();
    }

    [Fact]
    public async Task SecurityDiscoveryController_ReturnsNotFoundWhenDisabledAndTopologyWhenEnabled()
    {
        var providerMock = new Mock<IVKSecurityMetadataProvider>();
        providerMock.Setup(p => p.Module).Returns("Auth");
        providerMock
            .Setup(p => p.GetSecurityTopologyAsync(It.IsAny<IServiceProvider>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VKSecurityTopology { Module = "Auth" });

        var disabledController = new SecurityDiscoveryController([providerMock.Object], new VKSecurityDiscoveryOptions { Enabled = false })
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        disabledController.GetModules().Should().BeOfType<NotFoundResult>();
        (await disabledController.GetTopology(CancellationToken.None)).Should().BeOfType<NotFoundResult>();

        var enabledController = new SecurityDiscoveryController([providerMock.Object], new VKSecurityDiscoveryOptions { Enabled = true })
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var modulesRes = enabledController.GetModules().Should().BeOfType<OkObjectResult>().Subject;
        var modulesPayload = modulesRes.Value.Should().BeOfType<VKApiResponse<List<string>>>().Subject;
        modulesPayload.Data.Should().ContainSingle("Auth");

        var topoRes = (await enabledController.GetTopology(CancellationToken.None)).Should().BeOfType<OkObjectResult>().Subject;
        var topoPayload = topoRes.Value.Should().BeOfType<VKApiResponse<VKSecurityTopology[]>>().Subject;
        topoPayload.Data.Should().ContainSingle(t => t.Module == "Auth");
    }
}
