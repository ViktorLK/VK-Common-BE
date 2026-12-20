using FluentAssertions;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Steps;

public sealed class VKStepPoliciesTests
{
    [Fact]
    public void VKStepCircuitBreakerPolicy_ForKey_WhenValid_SetsKey()
    {
        var policy = VKStepCircuitBreakerPolicy.ForKey("openai-chat");

        policy.CircuitBreakerKey.Should().Be("openai-chat");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void VKStepCircuitBreakerPolicy_ForKey_WhenInvalid_ThrowsArgumentException(string? key)
    {
        var act = () => VKStepCircuitBreakerPolicy.ForKey(key!);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void VKStepTimeoutPolicy_FactoryMethods_SetExpectedTimeout()
    {
        var defaultPolicy = new VKStepTimeoutPolicy();
        var fromSeconds = VKStepTimeoutPolicy.FromSeconds(12.5);
        var fromTimeSpan = VKStepTimeoutPolicy.FromTimeSpan(TimeSpan.FromMinutes(2));

        defaultPolicy.Timeout.Should().Be(TimeSpan.FromSeconds(30));
        fromSeconds.Timeout.Should().Be(TimeSpan.FromSeconds(12.5));
        fromTimeSpan.Timeout.Should().Be(TimeSpan.FromMinutes(2));
    }

    [Fact]
    public void VKStepRetryPolicy_DefaultAndNone_HaveExpectedValues()
    {
        VKStepRetryPolicy.Default.MaxRetries.Should().Be(3);
        VKStepRetryPolicy.Default.InitialDelayMs.Should().Be(500);
        VKStepRetryPolicy.None.MaxRetries.Should().Be(0);
    }

    [Theory]
    [InlineData("Resilience.Timeout", true)]
    [InlineData("Network.Transient", true)]
    [InlineData("Api.RateLimit", true)]
    [InlineData("Http.429", true)]
    [InlineData("Http.503", true)]
    [InlineData("Http.504", true)]
    [InlineData("Validation.Failed", false)]
    [InlineData("", false)]
    public void VKStepRetryPolicy_IsTransient_DefaultHeuristic_ReturnsExpected(string code, bool expected)
    {
        var policy = VKStepRetryPolicy.Default;
        var error = new VKError(code, "test error", VKErrorType.Failure);

        policy.IsTransient(error).Should().Be(expected);
    }

    [Fact]
    public void VKStepRetryPolicy_IsTransient_WithCustomPredicate_UsesPredicate()
    {
        var policy = new VKStepRetryPolicy
        {
            IsTransientPredicate = err => err.Code == "Custom.Retryable"
        };

        policy.IsTransient(new VKError("Custom.Retryable", "desc", VKErrorType.Failure)).Should().BeTrue();
        policy.IsTransient(new VKError("Http.503", "desc", VKErrorType.Failure)).Should().BeFalse();
    }

    [Fact]
    public void VKStepRetryPolicy_CalculateDelay_WithoutJitter_ComputesExponentialBackoffAndRespectsCap()
    {
        var policy = new VKStepRetryPolicy
        {
            InitialDelayMs = 100,
            BackoffMultiplier = 2.0,
            MaxDelayMs = 300,
            UseJitter = false
        };

        policy.CalculateDelay(1).Should().Be(TimeSpan.FromMilliseconds(100));
        policy.CalculateDelay(2).Should().Be(TimeSpan.FromMilliseconds(200));
        policy.CalculateDelay(3).Should().Be(TimeSpan.FromMilliseconds(300));
    }

    [Fact]
    public void VKStepRetryPolicy_CalculateDelay_WithNonPositiveInitialDelay_ReturnsZero()
    {
        var policy = new VKStepRetryPolicy { InitialDelayMs = 0 };

        policy.CalculateDelay(1).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void VKStepRetryPolicy_CalculateDelay_WithJitter_RespectsBoundsAndMaxDelayCap()
    {
        var policy = new VKStepRetryPolicy
        {
            InitialDelayMs = 100,
            BackoffMultiplier = 2.0,
            MaxDelayMs = 150,
            UseJitter = true
        };

        var delay1 = policy.CalculateDelay(1);
        var delay2 = policy.CalculateDelay(2);

        delay1.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(80));
        delay1.Should().BeLessThanOrEqualTo(TimeSpan.FromMilliseconds(120));
        delay2.Should().BeLessThanOrEqualTo(TimeSpan.FromMilliseconds(150));
    }

    [Fact]
    public void VKStepResiliencePolicy_FluentHelpersAndImplicitConversion_WorkAsExpected()
    {
        VKStepResiliencePolicy fromRetry = VKStepRetryPolicy.None;
        fromRetry.Retry.Should().BeSameAs(VKStepRetryPolicy.None);

        var custom = VKStepResiliencePolicy.Default
            .WithProfile("custom-profile")
            .WithRetry(VKStepRetryPolicy.None)
            .WithTimeout(TimeSpan.FromSeconds(10))
            .WithCircuitBreaker("cb-key");

        custom.ProfileName.Should().Be("custom-profile");
        custom.Retry.Should().BeSameAs(VKStepRetryPolicy.None);
        custom.Timeout!.Timeout.Should().Be(TimeSpan.FromSeconds(10));
        custom.CircuitBreaker!.CircuitBreakerKey.Should().Be("cb-key");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void VKStepResiliencePolicy_WithProfileOrCircuitBreaker_WhenInvalid_ThrowsArgumentException(string? value)
    {
        var actProfile = () => VKStepResiliencePolicy.Default.WithProfile(value!);
        var actCb = () => VKStepResiliencePolicy.Default.WithCircuitBreaker(value!);

        actProfile.Should().Throw<ArgumentException>();
        actCb.Should().Throw<ArgumentException>();
    }
}
