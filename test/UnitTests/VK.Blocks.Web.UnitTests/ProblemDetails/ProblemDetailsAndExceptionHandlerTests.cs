using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.ExceptionHandling;
using VK.Blocks.Web.ProblemDetails.Internal;

namespace VK.Blocks.Web.UnitTests.ProblemDetails;

public sealed class ProblemDetailsAndExceptionHandlerTests : VKUnitTestBase
{
    [Theory]
    [InlineData(StatusCodes.Status400BadRequest, "Bad Request")]
    [InlineData(StatusCodes.Status401Unauthorized, "Unauthorized")]
    [InlineData(StatusCodes.Status403Forbidden, "Forbidden")]
    [InlineData(StatusCodes.Status404NotFound, "Not Found")]
    [InlineData(StatusCodes.Status409Conflict, "Conflict")]
    [InlineData(StatusCodes.Status500InternalServerError, "Internal Server Error")]
    public void DefaultProblemDetailsFactory_Create_MapsStatusTitleTimestampAndErrorCode(int statusCode, string expectedTitle)
    {
        var fakeTime = new VKFakeTimeProvider();
        var factory = new DefaultProblemDetailsFactory(fakeTime);
        var ctx = new DefaultHttpContext { TraceIdentifier = "trace-1" };
        ctx.Request.Path = "/api/orders";

        var result = factory.Create(ctx, new InvalidOperationException("Boom"), statusCode, "Order.Boom");

        result.Status.Should().Be(statusCode);
        result.Title.Should().Be(expectedTitle);
        result.Detail.Should().Be("Boom");
        result.Instance.Should().Be("/api/orders");
        result.ErrorCode.Should().Be("Order.Boom");
        result.Timestamp.Should().Be(fakeTime.GetUtcNow());
    }

    [Fact]
    public void ExceptionProblemDetailsMapper_InDevelopment_IncludesNestedDebugInfoMetadataAndErrors()
    {
        var fakeTime = new VKFakeTimeProvider();
        var envMock = new Mock<IHostEnvironment>();
        envMock.Setup(e => e.EnvironmentName).Returns(Environments.Development);

        var mapper = new ExceptionProblemDetailsMapper(fakeTime, envMock.Object);
        var source = new VKErrorResponse
        {
            Code = "Order.Invalid",
            Description = "Order payload is invalid.",
            Type = VKErrorType.Validation,
            DebugInfo = new VKErrorDebugInfo
            {
                Message = "Outer",
                Type = "System.InvalidOperationException",
                StackTrace = "at Foo()",
                InnerError = new VKErrorDebugInfo { Message = "Inner", Type = "System.Exception" }
            },
            Metadata = new Dictionary<string, object?> { ["field"] = "amount" },
            Errors = [new VKErrorDetail { Code = "Amount.Min", Detail = "Must be > 0" }]
        };

        var result = mapper.Map(source);

        result.Status.Should().Be(StatusCodes.Status400BadRequest);
        result.ErrorCode.Should().Be("Order.Invalid");
        result.Timestamp.Should().Be(fakeTime.GetUtcNow());
        result.DebugInfo.Should().NotBeNull();
        result.DebugInfo!.Message.Should().Be("Outer");
        result.DebugInfo.InnerError.Should().NotBeNull();
        result.DebugInfo.InnerError!.Message.Should().Be("Inner");
        result.Extensions.Should().ContainKey("field");
        result.Errors.Should().ContainSingle(e => e.Code == "Amount.Min");
    }

    [Fact]
    public void ExceptionProblemDetailsMapper_InProduction_StripsDebugInfo()
    {
        var fakeTime = new VKFakeTimeProvider();
        var envMock = new Mock<IHostEnvironment>();
        envMock.Setup(e => e.EnvironmentName).Returns(Environments.Production);

        var mapper = new ExceptionProblemDetailsMapper(fakeTime, envMock.Object);
        var source = new VKErrorResponse
        {
            Code = "System.Error",
            Description = "Internal failure",
            Type = VKErrorType.Failure,
            DebugInfo = new VKErrorDebugInfo { Message = "Secret stack", Type = "System.Exception" }
        };

        var result = mapper.Map(source);

        result.DebugInfo.Should().BeNull();
        result.Status.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [Fact]
    public async Task ExceptionHandler_WhenPipelineProducesErrorResponse_MapsAndWritesJson()
    {
        var pipelineMock = new Mock<IVKExceptionHandlerPipeline>();
        var errorResponse = new VKErrorResponse
        {
            Code = "Item.NotFound",
            Description = "Not found",
            Type = VKErrorType.NotFound
        };
        pipelineMock
            .Setup(p => p.HandleAsync(It.IsAny<VKExceptionContext>(), It.IsAny<CancellationToken>()))
            .Returns((VKExceptionContext ec, CancellationToken _) =>
                ValueTask.FromResult(VKResult<VKExceptionContext>.Success(ec with { ErrorResponse = errorResponse, Handled = true })));

        var mapperMock = new Mock<IVKMapper<VKErrorResponse, VKWebProblemDetails>>();
        mapperMock
            .Setup(m => m.Map(errorResponse))
            .Returns(new VKWebProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "NotFound",
                Detail = "Not found",
                ErrorCode = "Item.NotFound"
            });

        var factoryMock = new Mock<IVKProblemDetailsFactory>();
        var tenantMock = new Mock<IVKTenantCoordinate>();
        tenantMock.Setup(t => t.TenantId).Returns(VKTenantId.Default);
        var loggerMock = new Mock<ILogger<ExceptionHandler>>();

        var handler = new ExceptionHandler(
            pipelineMock.Object,
            factoryMock.Object,
            mapperMock.Object,
            tenantMock.Object,
            loggerMock.Object);

        var ctx = new DefaultHttpContext { TraceIdentifier = "trace-err-1" };
        using var responseStream = new MemoryStream();
        ctx.Response.Body = responseStream;

        var handled = await handler.TryHandleAsync(ctx, new KeyNotFoundException("Missing"), CancellationToken.None);

        handled.Should().BeTrue();
        ctx.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        responseStream.Position = 0;
        using var doc = await JsonDocument.ParseAsync(responseStream);
        doc.RootElement.ToString().Should().Contain("Item.NotFound");
    }

    [Fact]
    public async Task ExceptionHandler_WhenPipelineReturnsNullErrorResponse_FallsBackToFactory500()
    {
        var pipelineMock = new Mock<IVKExceptionHandlerPipeline>();
        pipelineMock
            .Setup(p => p.HandleAsync(It.IsAny<VKExceptionContext>(), It.IsAny<CancellationToken>()))
            .Returns((VKExceptionContext ec, CancellationToken _) =>
                ValueTask.FromResult(VKResult<VKExceptionContext>.Success(ec)));

        var factoryMock = new Mock<IVKProblemDetailsFactory>();
        factoryMock
            .Setup(f => f.Create(It.IsAny<HttpContext>(), It.IsAny<Exception>(), StatusCodes.Status500InternalServerError, null))
            .Returns(new VKWebProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Internal Server Error",
                Detail = "Unhandled",
                ErrorCode = "System.Unhandled"
            });

        var mapperMock = new Mock<IVKMapper<VKErrorResponse, VKWebProblemDetails>>();
        var tenantMock = new Mock<IVKTenantCoordinate>();
        tenantMock.Setup(t => t.TenantId).Returns(VKTenantId.Default);
        var loggerMock = new Mock<ILogger<ExceptionHandler>>();

        var handler = new ExceptionHandler(
            pipelineMock.Object,
            factoryMock.Object,
            mapperMock.Object,
            tenantMock.Object,
            loggerMock.Object);

        var ctx = new DefaultHttpContext();
        using var responseStream = new MemoryStream();
        ctx.Response.Body = responseStream;

        var handled = await handler.TryHandleAsync(ctx, new Exception("Unhandled"), CancellationToken.None);

        handled.Should().BeTrue();
        ctx.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        factoryMock.Verify(f => f.Create(ctx, It.IsAny<Exception>(), StatusCodes.Status500InternalServerError, null), Times.Once);
    }
}
