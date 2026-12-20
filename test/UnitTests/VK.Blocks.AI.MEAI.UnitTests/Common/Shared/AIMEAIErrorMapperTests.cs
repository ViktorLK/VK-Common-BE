using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using VK.Blocks.AI.MEAI;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Common.Shared;

public sealed class AIMEAIErrorMapperTests : VKUnitTestBase
{
    [Fact]
    public void Map_AISecurityException_ReturnsEmbeddedError()
    {
        var expectedError = VKAIErrors.PromptInjectionDetected;
        var exception = new AISecurityException(expectedError);

        var result = AIMEAIErrorMapper.Map(exception);

        result.Should().Be(expectedError);
    }

    [Fact]
    public void Map_ProviderAdapterReturnsMappedError_ReturnsAdapterError()
    {
        var exception = new InvalidOperationException("Provider error");
        var adapterMock = GetMock<IVKMEAIProviderAdapter>();
        adapterMock.Setup(a => a.TryMapException(exception, It.IsAny<TimeProvider>()))
            .Returns(VKAIErrors.ContextWindowExceeded);

        var result = AIMEAIErrorMapper.Map(exception, TimeProvider.System, [adapterMock.Object]);

        result.Should().Be(VKAIErrors.ContextWindowExceeded);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public void Map_ProviderAdapterExtractsAuthFailureStatus_ReturnsAuthenticationFailed(HttpStatusCode statusCode)
    {
        var exception = new InvalidOperationException("Auth failed");
        var adapterMock = GetMock<IVKMEAIProviderAdapter>();
        adapterMock.Setup(a => a.TryExtractHttpStatusCode(exception)).Returns((int)statusCode);

        var result = AIMEAIErrorMapper.Map(exception, TimeProvider.System, [adapterMock.Object]);

        result.Should().Be(VKAIErrors.AuthenticationFailed);
    }

    [Fact]
    public void Map_ProviderAdapterExtractsTooManyRequests_ReturnsRateLimited()
    {
        var exception = new InvalidOperationException("Rate limited");
        var adapterMock = GetMock<IVKMEAIProviderAdapter>();
        adapterMock.Setup(a => a.TryExtractHttpStatusCode(exception)).Returns((int)HttpStatusCode.TooManyRequests);

        var result = AIMEAIErrorMapper.Map(exception, TimeProvider.System, [adapterMock.Object]);

        result.Code.Should().Be(VKAIErrors.RateLimited().Code);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public void Map_HttpRequestExceptionAuthFailure_ReturnsAuthenticationFailed(HttpStatusCode statusCode)
    {
        var exception = new HttpRequestException("Auth failed", null, statusCode);

        var result = AIMEAIErrorMapper.Map(exception);

        result.Should().Be(VKAIErrors.AuthenticationFailed);
    }

    [Fact]
    public void Map_HttpRequestExceptionTooManyRequests_ReturnsRateLimited()
    {
        var exception = new HttpRequestException("Rate limited", null, HttpStatusCode.TooManyRequests);

        var result = AIMEAIErrorMapper.Map(exception);

        result.Code.Should().Be(VKAIErrors.RateLimited().Code);
    }

    [Fact]
    public void Map_HttpRequestExceptionNotFound_ReturnsInvalidModel()
    {
        var exception = new HttpRequestException("Not found", null, HttpStatusCode.NotFound);

        var result = AIMEAIErrorMapper.Map(exception);

        result.Should().Be(VKAIErrors.InvalidModel);
    }

    [Fact]
    public void Map_HttpRequestExceptionBadRequest_ReturnsInvalidRequest()
    {
        var exception = new HttpRequestException("Bad request", null, HttpStatusCode.BadRequest);

        var result = AIMEAIErrorMapper.Map(exception);

        result.Code.Should().Be(VKAIErrors.InvalidRequest("Bad request").Code);
    }

    [Fact]
    public void Map_HttpRequestExceptionWithoutStatusCode_ReturnsServiceUnavailable()
    {
        var exception = new HttpRequestException("Network failure");

        var result = AIMEAIErrorMapper.Map(exception);

        result.Should().Be(VKAIErrors.ServiceUnavailable);
    }

    [Fact]
    public void Map_HttpRequestExceptionServerError_ReturnsServiceUnavailable()
    {
        var exception = new HttpRequestException("Server error", null, HttpStatusCode.InternalServerError);

        var result = AIMEAIErrorMapper.Map(exception);

        result.Should().Be(VKAIErrors.ServiceUnavailable);
    }

    [Theory]
    [InlineData(typeof(OperationCanceledException))]
    [InlineData(typeof(TaskCanceledException))]
    [InlineData(typeof(TimeoutException))]
    public void Map_TimeoutOrCancellationException_ReturnsTimeout(Type exceptionType)
    {
        var exception = (Exception)Activator.CreateInstance(exceptionType)!;

        var result = AIMEAIErrorMapper.Map(exception);

        result.Should().Be(VKAIErrors.Timeout);
    }

    [Fact]
    public void MapToResult_Exception_ReturnsFailureResult()
    {
        var exception = new TimeoutException("Timed out");

        var result = AIMEAIErrorMapper.MapToResult<string>(exception);

        result.Should().BeFailure(VKAIErrors.Timeout.Code);
    }
}
