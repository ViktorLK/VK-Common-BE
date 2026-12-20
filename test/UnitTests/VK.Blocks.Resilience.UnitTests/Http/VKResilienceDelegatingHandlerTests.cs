using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Http.Internal;
using VK.Blocks.Resilience.UnitTests.Utilities;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Http;

public sealed class VKResilienceDelegatingHandlerTests
{
    private readonly Mock<IVKPolicyRegistry> _registryMock = new();
    private readonly Mock<IVKResiliencePipeline> _pipelineMock = new();
    private readonly FakeTimeProvider _timeProvider = new();

    private ServiceProvider CreateServiceProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_registryMock.Object);
        services.AddSingleton<TimeProvider>(_timeProvider);
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WhenPipelineNameIsInvalid_ThrowsArgumentException(string? pipelineName)
    {
        using var sp = CreateServiceProvider();

        var act = () => new ResilienceDelegatingHandler(pipelineName!, sp);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_WhenServiceProviderIsNull_ThrowsArgumentNullException()
    {
        var act = () => new ResilienceDelegatingHandler("test-pipeline", null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task SendAsync_WhenRequestIsNull_ThrowsArgumentNullException()
    {
        using var sp = CreateServiceProvider();
        var handler = new ResilienceDelegatingHandler("test-pipeline", sp)
        {
            InnerHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK))
        };
        using var invoker = new HttpMessageInvoker(handler);

        var act = async () => await invoker.SendAsync(null!, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task SendAsync_WhenResponseIs200Ok_ReturnsResponse()
    {
        _registryMock.Setup(r => r.GetPipeline("test-pipeline")).Returns(_pipelineMock.Object);
        _pipelineMock
            .Setup(p => p.ExecuteAsync(
                It.IsAny<Func<VKResilienceContext, CancellationToken, Task<VKResult<HttpResponseMessage>>>>(),
                It.IsAny<VKResilienceContext>(),
                It.IsAny<CancellationToken>()))
            .Returns((Func<VKResilienceContext, CancellationToken, Task<VKResult<HttpResponseMessage>>> action,
                VKResilienceContext ctx,
                CancellationToken ct) => action(ctx, ct));

        using var sp = CreateServiceProvider();
        var handler = new ResilienceDelegatingHandler("test-pipeline", sp)
        {
            InnerHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK))
        };
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/api/test");

        var response = await invoker.SendAsync(request, CancellationToken.None);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout, "Http.408", VKErrorType.Timeout)]
    [InlineData(HttpStatusCode.TooManyRequests, "Http.429", VKErrorType.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError, "Http.500", VKErrorType.ServiceUnavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "Http.503", VKErrorType.ServiceUnavailable)]
    public async Task SendAsync_WhenTransientStatusCodeReturned_ThrowsHttpRequestExceptionAndMapsError(
        HttpStatusCode statusCode,
        string expectedErrorCode,
        VKErrorType expectedErrorType)
    {
        VKResult<HttpResponseMessage>? capturedResult = null;

        _registryMock.Setup(r => r.GetPipeline("test-pipeline")).Returns(_pipelineMock.Object);
        _pipelineMock
            .Setup(p => p.ExecuteAsync(
                It.IsAny<Func<VKResilienceContext, CancellationToken, Task<VKResult<HttpResponseMessage>>>>(),
                It.IsAny<VKResilienceContext>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (Func<VKResilienceContext, CancellationToken, Task<VKResult<HttpResponseMessage>>> action,
                VKResilienceContext ctx,
                CancellationToken ct) =>
            {
                capturedResult = await action(ctx, ct);
                return capturedResult;
            });

        using var sp = CreateServiceProvider();
        var handler = new ResilienceDelegatingHandler("test-pipeline", sp)
        {
            InnerHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(statusCode))
        };
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/api/test");

        var act = async () => await invoker.SendAsync(request, CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>()
            .WithMessage("*test-pipeline*");

        capturedResult.Should().NotBeNull();
        capturedResult!.IsSuccess.Should().BeFalse();
        capturedResult.FirstError.Code.Should().Be(expectedErrorCode);
        capturedResult.FirstError.Type.Should().Be(expectedErrorType);
    }

    [Fact]
    public async Task SendAsync_WhenRetryAfterDeltaHeaderPresent_PopulatesContextRetryAfter()
    {
        VKResilienceContext? capturedContext = null;

        _registryMock.Setup(r => r.GetPipeline("test-pipeline")).Returns(_pipelineMock.Object);
        _pipelineMock
            .Setup(p => p.ExecuteAsync(
                It.IsAny<Func<VKResilienceContext, CancellationToken, Task<VKResult<HttpResponseMessage>>>>(),
                It.IsAny<VKResilienceContext>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (Func<VKResilienceContext, CancellationToken, Task<VKResult<HttpResponseMessage>>> action,
                VKResilienceContext ctx,
                CancellationToken ct) =>
            {
                capturedContext = ctx;
                return await action(ctx, ct);
            });

        using var sp = CreateServiceProvider();
        var handler = new ResilienceDelegatingHandler("test-pipeline", sp)
        {
            InnerHandler = new StubHttpMessageHandler(_ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(15));
                return response;
            })
        };
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/api/test");

        var act = async () => await invoker.SendAsync(request, CancellationToken.None);
        await act.Should().ThrowAsync<HttpRequestException>();

        capturedContext.Should().NotBeNull();
        capturedContext!.RetryAfter.Should().Be(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task SendAsync_WhenRetryAfterDateHeaderPresent_PopulatesContextRetryAfterUsingTimeProvider()
    {
        VKResilienceContext? capturedContext = null;
        var now = _timeProvider.GetUtcNow();
        var retryDate = now.AddSeconds(45);

        _registryMock.Setup(r => r.GetPipeline("test-pipeline")).Returns(_pipelineMock.Object);
        _pipelineMock
            .Setup(p => p.ExecuteAsync(
                It.IsAny<Func<VKResilienceContext, CancellationToken, Task<VKResult<HttpResponseMessage>>>>(),
                It.IsAny<VKResilienceContext>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (Func<VKResilienceContext, CancellationToken, Task<VKResult<HttpResponseMessage>>> action,
                VKResilienceContext ctx,
                CancellationToken ct) =>
            {
                capturedContext = ctx;
                return await action(ctx, ct);
            });

        using var sp = CreateServiceProvider();
        var handler = new ResilienceDelegatingHandler("test-pipeline", sp)
        {
            InnerHandler = new StubHttpMessageHandler(_ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(retryDate);
                return response;
            })
        };
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/api/test");

        var act = async () => await invoker.SendAsync(request, CancellationToken.None);
        await act.Should().ThrowAsync<HttpRequestException>();

        capturedContext.Should().NotBeNull();
        capturedContext!.RetryAfter.Should().BeCloseTo(TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(1));
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
