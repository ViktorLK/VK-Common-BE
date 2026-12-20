using FluentAssertions;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.DependencyInjection;

/// <summary>
/// Unit tests for Resilience options models and default values.
/// Follows AP.01, BB.05, and DL.01.
/// </summary>
public sealed class ResilienceOptionsTests
{
    [Fact]
    public void VKResilienceOptions_DefaultValues_AreInitialized()
    {
        var options = new VKResilienceOptions();
        options.Should().NotBeNull();
    }

    [Fact]
    public void VKCircuitBreakerOptions_DefaultValues_AreValid()
    {
        var options = new VKCircuitBreakerOptions();
        options.FailureThreshold.Should().BeGreaterThan(0).And.BeLessThanOrEqualTo(1.0);
        options.DurationOfBreak.Should().BeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public void VKRetryOptions_DefaultValues_AreValid()
    {
        var options = new VKRetryOptions();
        options.MaxRetries.Should().BeGreaterThanOrEqualTo(0);
        options.InitialDelay.Should().BeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public void VKTimeoutOptions_DefaultValues_AreValid()
    {
        var options = new VKTimeoutOptions();
        options.Duration.Should().BeGreaterThan(TimeSpan.Zero);
    }
}
