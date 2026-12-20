using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;

namespace VK.Blocks.Web.UnitTests.Common;

public sealed class VKApiControllerAndResponsesTests : VKUnitTestBase
{
    private sealed class TestApiController : VKApiController
    {
        public IActionResult InvokeHandle(VKResult result) => HandleResult(result);
        public IActionResult InvokeHandle<T>(VKResult<T> result) => HandleResult(result);
    }

    private sealed class StubPagedResult : IVKPagedResult
    {
        public System.Collections.IEnumerable Items { get; init; } = Array.Empty<string>();
        public int PageNumber { get; init; } = 1;
        public int PageSize { get; init; } = 10;
        public int TotalCount { get; init; } = 25;
        public int TotalPages => 3;
        public bool HasPreviousPage => PageNumber > 1;
        public bool HasNextPage => PageNumber < TotalPages;
    }

    private static TestApiController CreateController(TimeProvider? timeProvider = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(timeProvider ?? new VKFakeTimeProvider());
        var sp = services.BuildServiceProvider();

        var httpContext = new DefaultHttpContext
        {
            RequestServices = sp,
            TraceIdentifier = "trace-controller-1"
        };
        httpContext.Request.Path = "/api/test";

        return new TestApiController
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    [Fact]
    public void HandleResult_WhenNonGenericSuccess_ReturnsOkResult()
    {
        var controller = CreateController();

        var result = controller.InvokeHandle(VKResult.Success());

        result.Should().BeOfType<OkResult>();
    }

    [Fact]
    public void HandleResult_WhenGenericSuccess_WrapsInVKApiResponse()
    {
        var controller = CreateController();

        var result = controller.InvokeHandle(VKResult<string>.Success("hello"));

        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<VKApiResponse<string>>().Subject;
        response.Success.Should().BeTrue();
        response.Data.Should().Be("hello");
    }

    [Fact]
    public void HandleResult_WhenPagedSuccess_WrapsInVKPagedResponse()
    {
        var controller = CreateController();
        var paged = new StubPagedResult { Items = new[] { "a", "b" }, PageNumber = 2, PageSize = 10, TotalCount = 25 };

        var result = controller.InvokeHandle(VKResult<IVKPagedResult>.Success(paged));

        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<VKPagedResponse<object>>().Subject;
        response.Success.Should().BeTrue();
        response.PageNumber.Should().Be(2);
        response.TotalCount.Should().Be(25);
    }

    [Fact]
    public void HandleResult_WhenValidationErrors_Returns400WithTimestampAndDetails()
    {
        var fakeTime = new VKFakeTimeProvider();
        var controller = CreateController(fakeTime);
        var errors = new[]
        {
            new VKError("Field.A", "A invalid", VKErrorType.Validation),
            new VKError("Field.B", "B invalid", VKErrorType.Validation)
        };

        var result = controller.InvokeHandle(VKResult.Failure(errors));

        var obj = result.Should().BeOfType<ObjectResult>().Subject;
        obj.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        var details = obj.Value.Should().BeOfType<VKWebProblemDetails>().Subject;
        details.ErrorCode.Should().Be("Web.Validation.Error");
        details.Timestamp.Should().Be(fakeTime.GetUtcNow());
        details.Instance.Should().Be("/api/test");
        details.Errors.Should().HaveCount(2);
    }

    [Fact]
    public void HandleResult_WhenDomainError_MapsToCorrespondingStatusCode()
    {
        var controller = CreateController();

        var result = controller.InvokeHandle(VKResult<string>.Failure(new VKError("User.NotFound", "Missing user", VKErrorType.NotFound)));

        var obj = result.Should().BeOfType<ObjectResult>().Subject;
        obj.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        var details = obj.Value.Should().BeOfType<VKWebProblemDetails>().Subject;
        details.ErrorCode.Should().Be("User.NotFound");
    }
}
