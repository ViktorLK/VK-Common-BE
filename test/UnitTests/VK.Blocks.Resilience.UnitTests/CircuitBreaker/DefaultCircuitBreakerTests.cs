using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Resilience.CircuitBreaker.Internal;
using VK.Blocks.Resilience.UnitTests.Utilities;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.CircuitBreaker;

/// <summary>
/// Unit tests for <see cref="DefaultCircuitBreaker"/> and <see cref="CircuitBreakerResiliencePolicy"/>.
/// Follows AP.01, CS.01, CS.03, and DL.01.
/// </summary>
public sealed class DefaultCircuitBreakerTests
{
    private readonly FakeTimeProvider _timeProvider = new();
    private readonly VKCircuitBreakerOptions _options = new()
    {
        DurationOfBreak = TimeSpan.FromSeconds(30),
        MinimumThroughput = 3,
        FailureThreshold = 0.5,
        ConsecutiveFailureThreshold = 5,
        SlowCallDurationThreshold = TimeSpan.FromSeconds(2),
        SlowCallRateThreshold = 0.6,
        SamplingDuration = TimeSpan.FromMinutes(1),
        PermittedNumberOfCallsInHalfOpenState = 2
    };
    private readonly DefaultCircuitBreaker _breaker;

    public DefaultCircuitBreakerTests()
    {
        _breaker = new DefaultCircuitBreaker(_options, _timeProvider);
    }

    [Fact]
    public void IsAllowed_InitialState_ReturnsTrueAndStateIsClosed()
    {
        // Act
        var allowed = _breaker.IsAllowed("service-a");
        var state = _breaker.GetState("service-a");

        // Assert
        allowed.Should().BeTrue();
        state.Should().Be(VKCircuitState.Closed);
    }

    [Fact]
    public void RecordFailure_WhenFailureThresholdReached_TripsToOpenAndInvokesOnBreak()
    {
        // Arrange
        bool breakCallbackInvoked = false;
        var ex = new InvalidOperationException("API Error");

        // Act - Record 3 failures (meets MinimumThroughput=3 and FailureRatio=1.0 > 0.5)
        _breaker.RecordFailure("service-b", ex);
        _breaker.RecordFailure("service-b", ex);
        _breaker.RecordFailure(
            "service-b",
            ex,
            onBreak: (key, duration) =>
            {
                breakCallbackInvoked = true;
                key.Should().Be("service-b");
                duration.Should().Be(TimeSpan.FromSeconds(30));
            });

        // Assert
        _breaker.GetState("service-b").Should().Be(VKCircuitState.Open);
        _breaker.IsAllowed("service-b").Should().BeFalse();
        breakCallbackInvoked.Should().BeTrue();
    }

    [Fact]
    public void RecordOutcome_WhenSlowCallRateExceedsThreshold_TripsToOpen()
    {
        // Arrange - 3 successful slow calls (>= SlowCallDurationThreshold 2s, >= MinimumThroughput 3)
        var transitions = new List<(VKCircuitState Prev, VKCircuitState Next)>();
        _breaker.StateChanged += (_, prev, next, _) => transitions.Add((prev, next));

        // Act
        _breaker.RecordOutcome("slow-svc", isSuccess: true, elapsed: TimeSpan.FromSeconds(3));
        _breaker.RecordOutcome("slow-svc", isSuccess: true, elapsed: TimeSpan.FromSeconds(3));
        _breaker.RecordOutcome("slow-svc", isSuccess: true, elapsed: TimeSpan.FromSeconds(3));

        // Assert
        _breaker.GetState("slow-svc").Should().Be(VKCircuitState.Open);
        transitions.Should().ContainSingle().Which.Should().Be((VKCircuitState.Closed, VKCircuitState.Open));
    }

    [Fact]
    public void GetStateAndGetSnapshot_WhenCooldownExpired_DoNotMutateHalfOpenTrialsInFlight()
    {
        // Arrange
        var ex = new InvalidOperationException("Down");
        _breaker.RecordFailure("service-ro", ex);
        _breaker.RecordFailure("service-ro", ex);
        _breaker.RecordFailure("service-ro", ex);

        _timeProvider.Advance(TimeSpan.FromSeconds(31));

        // Act
        var state = _breaker.GetState("service-ro");
        var snapshot1 = _breaker.GetSnapshot("service-ro");
        var snapshot2 = _breaker.GetSnapshot("service-ro");

        // Assert
        state.Should().Be(VKCircuitState.HalfOpen);
        snapshot1.State.Should().Be(VKCircuitState.HalfOpen);
        snapshot1.HalfOpenTrialsInFlight.Should().Be(0);
        snapshot2.HalfOpenTrialsInFlight.Should().Be(0);
    }

    [Fact]
    public void IsAllowed_WhenCooldownExpires_TransitionsToHalfOpenAndAllowsProbationCalls()
    {
        // Arrange
        var ex = new InvalidOperationException("Down");
        _breaker.RecordFailure("service-c", ex);
        _breaker.RecordFailure("service-c", ex);
        _breaker.RecordFailure("service-c", ex);

        _breaker.GetState("service-c").Should().Be(VKCircuitState.Open);

        // Act - Advance time past cooldown
        _timeProvider.Advance(TimeSpan.FromSeconds(31));

        // Assert
        var firstTrial = _breaker.IsAllowed("service-c");
        _breaker.GetState("service-c").Should().Be(VKCircuitState.HalfOpen);
        var secondTrial = _breaker.IsAllowed("service-c");
        var thirdTrial = _breaker.IsAllowed("service-c"); // Exceeds PermittedNumberOfCallsInHalfOpenState=2

        firstTrial.Should().BeTrue();
        secondTrial.Should().BeTrue();
        thirdTrial.Should().BeFalse();
    }

    [Fact]
    public void ReleaseHalfOpenProbe_WhenProbeCancelledOrReleased_AllowsNextProbeWithoutLeak()
    {
        // Arrange
        var singleProbeBreaker = new DefaultCircuitBreaker(
            _options with { PermittedNumberOfCallsInHalfOpenState = 1 },
            _timeProvider);
        var ex = new InvalidOperationException("Down");
        singleProbeBreaker.RecordFailure("probe-key", ex);
        singleProbeBreaker.RecordFailure("probe-key", ex);
        singleProbeBreaker.RecordFailure("probe-key", ex);
        _timeProvider.Advance(TimeSpan.FromSeconds(31));

        // Act - Acquire single probe permit, verify second blocked, then release
        singleProbeBreaker.IsAllowed("probe-key").Should().BeTrue();
        singleProbeBreaker.GetSnapshot("probe-key").HalfOpenTrialsInFlight.Should().Be(1);
        singleProbeBreaker.IsAllowed("probe-key").Should().BeFalse();

        singleProbeBreaker.ReleaseHalfOpenProbe("probe-key");

        // Assert - Slot returned and never goes negative on repeated release
        singleProbeBreaker.GetSnapshot("probe-key").HalfOpenTrialsInFlight.Should().Be(0);
        singleProbeBreaker.ReleaseHalfOpenProbe("probe-key");
        singleProbeBreaker.GetSnapshot("probe-key").HalfOpenTrialsInFlight.Should().Be(0);
        singleProbeBreaker.IsAllowed("probe-key").Should().BeTrue();
    }

    [Fact]
    public async Task CircuitBreakerPolicy_WhenHalfOpenProbeCancelled_ReleasesProbeSlot()
    {
        // Arrange
        var singleProbeBreaker = new DefaultCircuitBreaker(
            _options with { PermittedNumberOfCallsInHalfOpenState = 1 },
            _timeProvider);
        var policy = new CircuitBreakerResiliencePolicy(
            key: "policy-probe",
            durationOfBreak: TimeSpan.FromSeconds(30),
            minimumThroughput: 3,
            failureRatio: 0.5,
            halfOpenPermittedCalls: 1,
            onBreak: null,
            onReset: null,
            circuitBreaker: singleProbeBreaker,
            timeProvider: _timeProvider);

        singleProbeBreaker.RecordOutcome("policy-probe", isSuccess: false);
        singleProbeBreaker.RecordOutcome("policy-probe", isSuccess: false);
        singleProbeBreaker.RecordOutcome("policy-probe", isSuccess: false);
        _timeProvider.Advance(TimeSpan.FromSeconds(31));

        using var cts = new CancellationTokenSource();
        var ctx = VKResilienceContext.Create("op");

        // Act - Probe throws caller-initiated cancellation
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await policy.ExecuteAsync<string>(
                (_, ct) =>
                {
                    cts.Cancel();
                    ct.ThrowIfCancellationRequested();
                    return Task.FromResult(VKResult.Success("unreachable"));
                },
                ctx,
                cts.Token);
        });

        // Assert - HalfOpen probe slot was released and next probe succeeds to Close circuit
        singleProbeBreaker.GetState("policy-probe").Should().Be(VKCircuitState.HalfOpen);
        singleProbeBreaker.GetSnapshot("policy-probe").HalfOpenTrialsInFlight.Should().Be(0);

        var recovery = await policy.ExecuteAsync(
            (_, _) => Task.FromResult(VKResult.Success("ok")),
            ctx,
            CancellationToken.None);

        recovery.IsSuccess.Should().BeTrue();
        singleProbeBreaker.GetState("policy-probe").Should().Be(VKCircuitState.Closed);
    }

    [Fact]
    public void RecordCooldown_WhenOpen_ExtendsMonotonicallyAndNeverShrinks()
    {
        // Arrange
        var start = _timeProvider.GetUtcNow();
        _breaker.RecordCooldown("cooldown-svc", TimeSpan.FromSeconds(60), "429 initial");
        var initialUntil = _breaker.GetCooldownUntil("cooldown-svc");
        initialUntil.Should().Be(start.AddSeconds(60));

        // Act 1 - Shorter cooldown should NOT shrink existing CooldownUntil
        _breaker.RecordCooldown("cooldown-svc", TimeSpan.FromSeconds(10), "shorter retry-after");
        _breaker.GetCooldownUntil("cooldown-svc").Should().Be(initialUntil);

        // Act 2 - Longer cooldown should extend CooldownUntil
        _breaker.RecordCooldown("cooldown-svc", TimeSpan.FromSeconds(120), "longer retry-after");
        _breaker.GetCooldownUntil("cooldown-svc").Should().Be(start.AddSeconds(120));
    }

    [Fact]
    public void Isolate_WhenCalled_PreventsAutoRecoveryUntilExplicitReset()
    {
        // Arrange & Act
        _breaker.Isolate("iso-svc", "Manual maintenance");

        // Assert - Remains Isolated across time advance, success, failure, and cooldown
        _breaker.GetState("iso-svc").Should().Be(VKCircuitState.Isolated);
        _breaker.IsAllowed("iso-svc").Should().BeFalse();

        _timeProvider.Advance(TimeSpan.FromHours(12));
        _breaker.RecordOutcome("iso-svc", isSuccess: true);
        _breaker.RecordOutcome("iso-svc", isSuccess: false);
        _breaker.RecordCooldown("iso-svc", TimeSpan.FromSeconds(10));

        _breaker.GetState("iso-svc").Should().Be(VKCircuitState.Isolated);
        _breaker.IsAllowed("iso-svc").Should().BeFalse();

        // Act - Explicit Reset restores Closed
        _breaker.Reset("iso-svc");
        _breaker.GetState("iso-svc").Should().Be(VKCircuitState.Closed);
        _breaker.IsAllowed("iso-svc").Should().BeTrue();
    }

    [Fact]
    public void RecordSuccess_WhenHalfOpen_TransitionsBackToClosedAndInvokesOnReset()
    {
        // Arrange
        var ex = new InvalidOperationException("Down");
        _breaker.RecordFailure("service-d", ex);
        _breaker.RecordFailure("service-d", ex);
        _breaker.RecordFailure("service-d", ex);

        _timeProvider.Advance(TimeSpan.FromSeconds(31));
        _breaker.IsAllowed("service-d"); // Transition to HalfOpen

        bool resetInvoked = false;

        // Act
        _breaker.RecordSuccess("service-d", onReset: key =>
        {
            resetInvoked = true;
            key.Should().Be("service-d");
        });

        // Assert
        _breaker.GetState("service-d").Should().Be(VKCircuitState.Closed);
        _breaker.IsAllowed("service-d").Should().BeTrue();
        resetInvoked.Should().BeTrue();
    }

    [Fact]
    public void RecordFailure_WhenHalfOpen_ImmediatelyTripsBackToOpen()
    {
        // Arrange
        var ex = new InvalidOperationException("Down");
        _breaker.RecordFailure("service-e", ex);
        _breaker.RecordFailure("service-e", ex);
        _breaker.RecordFailure("service-e", ex);

        _timeProvider.Advance(TimeSpan.FromSeconds(31));
        _breaker.IsAllowed("service-e"); // HalfOpen

        // Act - probation call fails
        _breaker.RecordFailure("service-e", ex);

        // Assert
        _breaker.GetState("service-e").Should().Be(VKCircuitState.Open);
        _breaker.IsAllowed("service-e").Should().BeFalse();
    }

    [Fact]
    public void GetKeysOnCooldown_ReturnsAllKeysInOpenState()
    {
        // Arrange
        var ex = new InvalidOperationException("Error");
        _breaker.RecordFailure("svc-1", ex);
        _breaker.RecordFailure("svc-1", ex);
        _breaker.RecordFailure("svc-1", ex);

        _breaker.RecordFailure("svc-2", ex);
        _breaker.RecordFailure("svc-2", ex);
        _breaker.RecordFailure("svc-2", ex);

        // Act
        var cooldownKeys = _breaker.GetKeysOnCooldown();

        // Assert
        cooldownKeys.Should().Contain(new[] { "svc-1", "svc-2" });
    }

    [Fact]
    public void StateMachine_RandomOperationSequences_PreserveInvariants()
    {
        // Property-based invariant check across 300 seeded randomized operations
        var rng = new Random(20261118);
        const string key = "prop-svc";

        for (int step = 0; step < 300; step++)
        {
            var prevState = _breaker.GetState(key);
            var prevCooldown = _breaker.GetCooldownUntil(key);
            int op = rng.Next(9);

            switch (op)
            {
                case 0:
                    _breaker.IsAllowed(key);
                    break;
                case 1:
                    _breaker.RecordOutcome(key, isSuccess: true, elapsed: TimeSpan.FromMilliseconds(rng.Next(10, 4000)));
                    break;
                case 2:
                    _breaker.RecordOutcome(key, isSuccess: false, elapsed: TimeSpan.FromMilliseconds(rng.Next(10, 4000)), failureReason: "err");
                    break;
                case 3:
                    {
                        var span = TimeSpan.FromSeconds(rng.Next(1, 120));
                        _breaker.RecordCooldown(key, span, "cooldown");
                        if (prevState == VKCircuitState.Open && prevCooldown.HasValue)
                        {
                            _breaker.GetCooldownUntil(key).Should().BeOnOrAfter(prevCooldown.Value);
                        }
                        break;
                    }
                case 4:
                    _breaker.ReleaseHalfOpenProbe(key);
                    break;
                case 5:
                    _breaker.Isolate(key, "manual");
                    _breaker.GetState(key).Should().Be(VKCircuitState.Isolated);
                    break;
                case 6:
                    _breaker.Reset(key);
                    _breaker.GetState(key).Should().Be(VKCircuitState.Closed);
                    break;
                case 7:
                case 8:
                    _timeProvider.Advance(TimeSpan.FromSeconds(rng.Next(1, 45)));
                    if (prevState == VKCircuitState.Isolated)
                    {
                        _breaker.GetState(key).Should().Be(VKCircuitState.Isolated);
                    }
                    break;
            }

            var snapshot = _breaker.GetSnapshot(key);
            snapshot.HalfOpenTrialsInFlight.Should().BeGreaterThanOrEqualTo(0);
            snapshot.HalfOpenTrialsInFlight.Should().BeLessThanOrEqualTo(_options.PermittedNumberOfCallsInHalfOpenState);
        }
    }
}
