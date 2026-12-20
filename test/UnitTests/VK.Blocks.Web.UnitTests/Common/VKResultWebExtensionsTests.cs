using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using VK.Blocks.Core;
using VK.Blocks.Web.ProblemDetails.Internal;

namespace VK.Blocks.Web.UnitTests.Common;

public sealed class VKResultWebExtensionsTests : VKUnitTestBase
{
    [Fact]
    public void ToActionResult_WhenVKResultSuccess_ReturnsNoContent()
    {
        var result = VKResult.Success().ToActionResult();

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public void ToActionResult_WhenVKResultFailure_ReturnsProblemDetails()
    {
        var error = new VKError("Order.NotFound", "Order was not found.", VKErrorType.NotFound);

        var actionResult = VKResult.Failure(error).ToActionResult();

        var objectResult = actionResult.Should().BeOfType<ObjectResult>().Subject;
        objectResult.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        var details = objectResult.Value.Should().BeOfType<VKWebProblemDetails>().Subject;
        details.ErrorCode.Should().Be("Order.NotFound");
        details.Detail.Should().Be("Order was not found.");
    }

    [Fact]
    public void ToActionResultT_WhenSuccess_ReturnsOkObjectResult()
    {
        var actionResult = VKResult<string>.Success("payload").ToActionResult();

        var ok = actionResult.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().Be("payload");
    }

    [Fact]
    public void ToCreatedAtActionResult_WithStaticRouteValues_Returns201OnSuccessAndProblemOnFailure()
    {
        var okAction = VKResult<int>.Success(42).ToCreatedAtActionResult("GetById", new { id = 42 });
        var created = okAction.Should().BeOfType<CreatedAtActionResult>().Subject;
        created.ActionName.Should().Be("GetById");
        created.Value.Should().Be(42);

        VKResult<int> failRes = VKResult.Failure<int>(new VKError("Item.Conflict", "Duplicate", VKErrorType.Conflict));
        var failAction = failRes
            .ToCreatedAtActionResult("GetById", new { id = 42 });
        failAction.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status409Conflict);
    }

    [Fact]
    public void ToCreatedAtActionResult_WithRouteValuesFactory_InvokesFactoryOnlyOnSuccess()
    {
        bool invoked = false;
        var okAction = VKResult<string>.Success("abc").ToCreatedAtActionResult("Get", v =>
        {
            invoked = true;
            return new { id = v };
        });

        invoked.Should().BeTrue();
        okAction.Should().BeOfType<CreatedAtActionResult>().Which.Value.Should().Be("abc");

        invoked = false;
        VKResult<string> failStrRes = VKResult.Failure<string>(new VKError("Bad", "Invalid", VKErrorType.Validation));
        var failAction = failStrRes
            .ToCreatedAtActionResult("Get", _ =>
            {
                invoked = true;
                return null;
            });

        invoked.Should().BeFalse();
        failAction.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public void ToProblemDetailsResult_WhenEmptyErrors_Returns500InternalError()
    {
        var actionResult = Array.Empty<VKError>().ToProblemDetailsResult();

        var obj = actionResult.Should().BeOfType<ObjectResult>().Subject;
        obj.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        var details = obj.Value.Should().BeOfType<VKWebProblemDetails>().Subject;
        details.ErrorCode.Should().Be("System.InternalError");
    }

    [Fact]
    public void ToProblemDetailsResult_WhenAllValidationErrors_Returns400WithErrorsList()
    {
        var errors = new[]
        {
            new VKError("Name.Required", "Name is required.", VKErrorType.Validation),
            new VKError("Email.Invalid", "Email is invalid.", VKErrorType.Validation)
        };

        var obj = errors.ToProblemDetailsResult().Should().BeOfType<ObjectResult>().Subject;
        obj.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        var details = obj.Value.Should().BeOfType<VKWebProblemDetails>().Subject;
        details.ErrorCode.Should().Be("Web.Validation.Error");
        details.Errors.Should().HaveCount(2);
        details.Errors![0].Code.Should().Be("Name.Required");
    }

    [Fact]
    public void ToProblemDetailsResult_SingleErrorOverload_MapsStatusCode()
    {
        var error = new VKError("Auth.Denied", "Forbidden", VKErrorType.Forbidden);

        var obj = error.ToProblemDetailsResult().Should().BeOfType<ObjectResult>().Subject;
        obj.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Theory]
    [InlineData(VKErrorType.None, StatusCodes.Status200OK)]
    [InlineData(VKErrorType.Validation, StatusCodes.Status400BadRequest)]
    [InlineData(VKErrorType.Unauthorized, StatusCodes.Status401Unauthorized)]
    [InlineData(VKErrorType.Forbidden, StatusCodes.Status403Forbidden)]
    [InlineData(VKErrorType.NotFound, StatusCodes.Status404NotFound)]
    [InlineData(VKErrorType.Conflict, StatusCodes.Status409Conflict)]
    [InlineData(VKErrorType.PreconditionFailed, StatusCodes.Status412PreconditionFailed)]
    [InlineData(VKErrorType.TooManyRequests, StatusCodes.Status429TooManyRequests)]
    [InlineData(VKErrorType.Failure, StatusCodes.Status500InternalServerError)]
    [InlineData(VKErrorType.ExternalError, StatusCodes.Status502BadGateway)]
    [InlineData(VKErrorType.ServiceUnavailable, StatusCodes.Status503ServiceUnavailable)]
    [InlineData(VKErrorType.Timeout, StatusCodes.Status504GatewayTimeout)]
    public void ErrorTypeExtensions_ToStatusCode_MapsAllErrorTypes(VKErrorType errorType, int expectedStatus)
    {
        errorType.ToStatusCode().Should().Be(expectedStatus);
    }
}
