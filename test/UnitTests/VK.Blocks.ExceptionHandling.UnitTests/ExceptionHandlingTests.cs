using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.ExceptionHandling;
using VK.Blocks.ExceptionHandling.Resolution.Internal;

namespace VK.Blocks.ExceptionHandling.UnitTests;

public sealed class ExceptionHandlingTests
{
    [Fact]
    public void ExceptionModels_ShouldExposeExpectedCodesAndTypes()
    {
        var inner = new InvalidOperationException("root");
        var biz = new VKBusinessException("Order.Invalid", "Invalid order", VKErrorType.Failure, inner);
        biz.ErrorCode.Should().Be("Order.Invalid");
        biz.ErrorType.Should().Be(VKErrorType.Failure);
        biz.Message.Should().Be("Invalid order");
        biz.InnerException.Should().BeSameAs(inner);

        var notFound = new VKNotFoundException("Order.NotFound", "Order missing");
        notFound.ErrorCode.Should().Be("Order.NotFound");
        notFound.ErrorType.Should().Be(VKErrorType.NotFound);

        var conflict = new VKConflictException("Order.Conflict", "Order already shipped");
        conflict.ErrorCode.Should().Be("Order.Conflict");
        conflict.ErrorType.Should().Be(VKErrorType.Conflict);

        IReadOnlyList<VKErrorDetail> details = [new VKErrorDetail { Code = "Name.Required", Detail = "Name is required" }];
        var validation = new VKValidationException("Validation failed", details);
        validation.ErrorCode.Should().Be("Validation.Error");
        validation.ErrorType.Should().Be(VKErrorType.Validation);
        validation.Errors.Should().BeEquivalentTo(details);

        var actBlank = () => new VKBusinessException("  ", "msg");
        actBlank.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task DefaultExceptionHandler_WithUnhandledException_ShouldMaskTenantIdAndRespectIncludeDetails()
    {
        var handlerHide = new DefaultExceptionHandler(
            NullLogger<DefaultExceptionHandler>.Instance,
            new VKResolutionOptions { IncludeExceptionDetails = false });

        var ctx = new VKExceptionContext(new InvalidOperationException("secret db error"))
        {
            TraceId = "trace-123",
            TenantId = "tenant-abcdef"
        };

        handlerHide.CanHandle(ctx).Should().BeTrue();
        handlerHide.CanHandle(ctx with { ErrorResponse = new VKErrorResponse { Code = "X", Description = "Y", Type = VKErrorType.Failure } }).Should().BeFalse();

        var resultHide = await handlerHide.HandleAsync(ctx, CancellationToken.None);
        resultHide.IsSuccess.Should().BeTrue();
        resultHide.Value!.Handled.Should().BeTrue();
        resultHide.Value.ErrorResponse!.Code.Should().Be(VKExceptionHandlingErrors.Unhandled.Code);
        resultHide.Value.ErrorResponse.Description.Should().Be(VKExceptionHandlingErrors.Unhandled.Description);
        resultHide.Value.ErrorResponse.Description.Should().NotContain("secret db error");
        resultHide.Value.ErrorResponse.TraceId.Should().Be("trace-123");
        resultHide.Value.ErrorResponse.Metadata!["TenantId"].Should().Be("tena****");

        var handlerShow = new DefaultExceptionHandler(
            NullLogger<DefaultExceptionHandler>.Instance,
            new VKResolutionOptions { IncludeExceptionDetails = true });

        var shortTenantCtx = ctx with { TenantId = "abc" };
        var resultShow = await handlerShow.HandleAsync(shortTenantCtx, CancellationToken.None);
        resultShow.IsSuccess.Should().BeTrue();
        resultShow.Value!.ErrorResponse!.Description.Should().Contain("secret db error");
        resultShow.Value.ErrorResponse.Metadata!["TenantId"].Should().Be("****");
    }

    [Fact]
    public async Task DefaultExceptionHandler_WithValidationException_ShouldPreserveCodeTypeAndSubErrors()
    {
        var handler = new DefaultExceptionHandler(
            NullLogger<DefaultExceptionHandler>.Instance,
            new VKResolutionOptions { IncludeExceptionDetails = false });

        IReadOnlyList<VKErrorDetail> details = [new VKErrorDetail { Code = "Email.Invalid", Detail = "Email format invalid" }];
        var ex = new VKValidationException("Invalid input", details);
        var ctx = new VKExceptionContext(ex) { TraceId = "trace-val" };

        var result = await handler.HandleAsync(ctx, CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        result.Value!.ErrorResponse!.Code.Should().Be("Validation.Error");
        result.Value.ErrorResponse.Type.Should().Be(VKErrorType.Validation);
        result.Value.ErrorResponse.Description.Should().Be("Invalid input");
        result.Value.ErrorResponse.Errors.Should().BeEquivalentTo(details);
    }

    [Fact]
    public async Task DefaultExceptionHandler_WithNotFoundException_ShouldMapCodeAndType()
    {
        var handler = new DefaultExceptionHandler(
            NullLogger<DefaultExceptionHandler>.Instance,
            new VKResolutionOptions());

        var ctx = new VKExceptionContext(new VKNotFoundException("Item.Missing", "Item 42 not found"));
        var result = await handler.HandleAsync(ctx, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ErrorResponse!.Code.Should().Be("Item.Missing");
        result.Value.ErrorResponse.Type.Should().Be(VKErrorType.NotFound);
        result.Value.ErrorResponse.Description.Should().Be("Item 42 not found");
    }

    [Fact]
    public async Task ExceptionHandlerPipeline_ShouldSelectFirstMatchingHandlerAndFlagValidation()
    {
        VKExceptionContext? capturedCtx = null;

        var skipHandler = new Mock<IVKExceptionHandler>();
        skipHandler.Setup(h => h.CanHandle(It.IsAny<VKExceptionContext>())).Returns(false);

        var matchingHandler = new Mock<IVKExceptionHandler>();
        matchingHandler.Setup(h => h.CanHandle(It.IsAny<VKExceptionContext>())).Returns(true);
        matchingHandler
            .Setup(h => h.HandleAsync(It.IsAny<VKExceptionContext>(), It.IsAny<CancellationToken>()))
            .Callback<VKExceptionContext, CancellationToken>((c, _) => capturedCtx = c)
            .ReturnsAsync((VKExceptionContext c, CancellationToken _) => VKResult.Success(c));

        var pipeline = new ExceptionHandlerPipeline(
            [skipHandler.Object, matchingHandler.Object],
            NullLogger<ExceptionHandlerPipeline>.Instance,
            new VKResolutionOptions());

        var ex = new VKValidationException("bad", []);
        var result = await pipeline.HandleAsync(new VKExceptionContext(ex) { TraceId = "t-1" }, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Handled.Should().BeTrue();
        capturedCtx!.IsValidation.Should().BeTrue();
        matchingHandler.Verify(h => h.HandleAsync(It.IsAny<VKExceptionContext>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExceptionHandlerPipeline_WhenHandlerFails_ShouldPropagateFailureErrors()
    {
        var expectedError = VKError.Failure("Handler.Failed", "boom");
        var failingHandler = new Mock<IVKExceptionHandler>();
        failingHandler.Setup(h => h.CanHandle(It.IsAny<VKExceptionContext>())).Returns(true);
        failingHandler
            .Setup(h => h.HandleAsync(It.IsAny<VKExceptionContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKExceptionContext>(expectedError));

        var pipeline = new ExceptionHandlerPipeline(
            [failingHandler.Object],
            NullLogger<ExceptionHandlerPipeline>.Instance,
            new VKResolutionOptions());

        var result = await pipeline.HandleAsync(new VKExceptionContext(new Exception("err")), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().ContainSingle(e => e.Code == "Handler.Failed");
    }

    [Fact]
    public async Task ExceptionHandlerPipeline_WhenNoHandlerMatches_ShouldReturnPipelineFailure()
    {
        var pipeline = new ExceptionHandlerPipeline(
            [],
            NullLogger<ExceptionHandlerPipeline>.Instance,
            new VKResolutionOptions());

        var result = await pipeline.HandleAsync(new VKExceptionContext(new Exception("err")), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().ContainSingle(e => e.Code == VKExceptionHandlingErrors.PipelineFailure.Code);
    }
}
