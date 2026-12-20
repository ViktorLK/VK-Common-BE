using FluentAssertions;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Common;

public sealed class ResilienceExceptionTests
{
    [Fact]
    public void VKResilienceRejectedException_WithError_SetsErrorAndMessage()
    {
        var error = new VKError("Resilience.Rejected", "Something failed");
        var ex = new VKResilienceRejectedException(error);

        ex.Error.Should().Be(error);
        ex.Message.Should().Contain("Something failed");
        ex.InnerException.Should().BeNull();
    }

    [Fact]
    public void TypedResilienceExceptions_PreserveStateAndMetadata()
    {
        var circuitEx = new VKCircuitBrokenException(VKCircuitState.Open, error: VKResilienceErrors.CircuitBreakerOpen);
        circuitEx.State.Should().Be(VKCircuitState.Open);
        circuitEx.Error.Should().Be(VKResilienceErrors.CircuitBreakerOpen);

        var rateLimitEx = new VKRateLimitRejectedException(TimeSpan.FromSeconds(5), error: VKResilienceErrors.RateLimitExceeded);
        rateLimitEx.RetryAfter.Should().Be(TimeSpan.FromSeconds(5));
        rateLimitEx.Error.Should().Be(VKResilienceErrors.RateLimitExceeded);

        var timeoutEx = new VKTimeoutRejectedException(error: VKResilienceErrors.Timeout);
        timeoutEx.Error.Should().Be(VKResilienceErrors.Timeout);

        var bulkheadEx = new VKBulkheadRejectedException(error: VKResilienceErrors.BulkheadExceeded);
        bulkheadEx.Error.Should().Be(VKResilienceErrors.BulkheadExceeded);
    }
}
