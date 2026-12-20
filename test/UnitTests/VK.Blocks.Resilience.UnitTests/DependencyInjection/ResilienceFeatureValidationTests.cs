using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.DependencyInjection;

/// <summary>
/// Unit tests for Resilience feature options validation (<see cref="IValidateOptions{TOptions}"/>).
/// Follows AP.01, BB.05, and DL.01.
/// </summary>
public sealed class ResilienceFeatureValidationTests
{
    private static ServiceProvider BuildProviderWithAllFeatures()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddVKCoreBlock(configuration);
        services.AddVKResilienceBlockWithDefaultFeatures(configuration);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void CircuitBreakerOptions_Validation_CoversValidAndInvalidCases()
    {
        using var provider = BuildProviderWithAllFeatures();
        var validator = provider.GetRequiredService<IValidateOptions<VKCircuitBreakerOptions>>();

        validator.Validate(null, new VKCircuitBreakerOptions()).Succeeded.Should().BeTrue();
        validator.Validate(null, new VKCircuitBreakerOptions { FailureThreshold = 0 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKCircuitBreakerOptions { FailureThreshold = 1.1 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKCircuitBreakerOptions { DurationOfBreak = TimeSpan.Zero }).Failed.Should().BeTrue();
        validator.Validate(null, new VKCircuitBreakerOptions { MinimumThroughput = -1 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKCircuitBreakerOptions { ConsecutiveFailureThreshold = -1 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKCircuitBreakerOptions { SlowCallDurationThreshold = TimeSpan.Zero }).Failed.Should().BeTrue();
        validator.Validate(null, new VKCircuitBreakerOptions { SlowCallRateThreshold = 0 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKCircuitBreakerOptions { SlowCallRateThreshold = 1.1 }).Failed.Should().BeTrue();
    }

    [Fact]
    public void RetryOptions_Validation_CoversValidAndInvalidCases()
    {
        using var provider = BuildProviderWithAllFeatures();
        var validator = provider.GetRequiredService<IValidateOptions<VKRetryOptions>>();

        validator.Validate(null, new VKRetryOptions()).Succeeded.Should().BeTrue();
        validator.Validate(null, new VKRetryOptions { MaxRetries = -1 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKRetryOptions { InitialDelay = TimeSpan.Zero }).Failed.Should().BeTrue();
        validator.Validate(null, new VKRetryOptions { InitialDelay = TimeSpan.FromSeconds(5), MaxDelay = TimeSpan.FromSeconds(1) }).Failed.Should().BeTrue();
        validator.Validate(null, new VKRetryOptions { BackoffMultiplier = 0 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKRetryOptions { BackoffType = unchecked((VKRetryBackoffType)999) }).Failed.Should().BeTrue();
        validator.Validate(null, new VKRetryOptions { RetryBudgetRatio = 0 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKRetryOptions { RetryBudgetRatio = 1.1 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKRetryOptions { MinRetriesPerSecond = -1 }).Failed.Should().BeTrue();
    }

    [Fact]
    public void TimeoutOptions_Validation_CoversValidAndInvalidCases()
    {
        using var provider = BuildProviderWithAllFeatures();
        var validator = provider.GetRequiredService<IValidateOptions<VKTimeoutOptions>>();

        validator.Validate(null, new VKTimeoutOptions()).Succeeded.Should().BeTrue();
        validator.Validate(null, new VKTimeoutOptions { Duration = TimeSpan.Zero }).Failed.Should().BeTrue();
        validator.Validate(null, new VKTimeoutOptions { TotalTimeout = TimeSpan.Zero }).Failed.Should().BeTrue();
        validator.Validate(null, new VKTimeoutOptions { AttemptTimeout = TimeSpan.Zero }).Failed.Should().BeTrue();
    }
}
