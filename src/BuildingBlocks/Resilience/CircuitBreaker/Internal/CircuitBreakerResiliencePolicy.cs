using System;
using System.Threading;
using System.Threading.Tasks;
using Polly;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;

namespace VK.Blocks.Resilience.CircuitBreaker.Internal;

// [AP.01] sealed
internal sealed class CircuitBreakerResiliencePolicy : IVKResiliencePolicy, IPollyStrategyContributor
{
    private readonly string _key;
    private readonly TimeSpan? _durationOfBreak;
    private readonly int _minimumThroughput;
    private readonly double _failureRatio;
    private readonly int _halfOpenPermittedCalls;
    private readonly Action<string, TimeSpan, VKResilienceContext>? _onBreak;
    private readonly Action<string, VKResilienceContext>? _onReset;
    private readonly IVKCircuitBreaker _circuitBreaker;
    private readonly Func<VKResilienceContext, string>? _keySelector;
    private readonly TimeProvider _timeProvider;
    private readonly Lazy<ResiliencePipeline<VKResult>> _standalonePipeline;

    public VKResilienceMetadata Metadata { get; }

    public CircuitBreakerResiliencePolicy(
        string key,
        TimeSpan? durationOfBreak,
        int minimumThroughput,
        double failureRatio,
        int halfOpenPermittedCalls,
        Action<string, TimeSpan, VKResilienceContext>? onBreak,
        Action<string, VKResilienceContext>? onReset,
        IVKCircuitBreaker circuitBreaker,
        int order = 300,
        Func<VKResilienceContext, string>? keySelector = null,
        TimeProvider? timeProvider = null)
    {
        _key = VKGuard.NotNullOrWhiteSpace(key);
        _durationOfBreak = durationOfBreak;
        _minimumThroughput = minimumThroughput;
        _failureRatio = failureRatio;
        _halfOpenPermittedCalls = Math.Max(1, halfOpenPermittedCalls);
        _onBreak = onBreak;
        _onReset = onReset;
        _circuitBreaker = VKGuard.NotNull(circuitBreaker);
        _keySelector = keySelector;
        // [CS.06] injected time source
        _timeProvider = timeProvider ?? TimeProvider.System;

        Metadata = new VKResilienceMetadata
        {
            StrategyName = "CircuitBreaker",
            Key = _key,
            Order = order,
            Description = $"Key: {_key}, MinThroughput: {_minimumThroughput}, FailureRatio: {_failureRatio}, HalfOpenPermitted: {_halfOpenPermittedCalls}"
        };

        _standalonePipeline = new Lazy<ResiliencePipeline<VKResult>>(BuildStandalonePipeline);
    }

    public void Configure(ResiliencePipelineBuilder<VKResult> builder)
    {
        VKGuard.NotNull(builder);
        builder.AddStrategy(_ => new CircuitBreakerStrategy(this));
    }

    public Task<VKResult<T>> ExecuteAsync<T>(
        Func<VKResilienceContext, CancellationToken, Task<VKResult<T>>> action,
        VKResilienceContext context,
        CancellationToken cancellationToken = default) =>
        PollyPolicyExecutionHelper.ExecuteAsync(_standalonePipeline.Value, action, context, cancellationToken);

    public Task<VKResult> ExecuteAsync(
        Func<VKResilienceContext, CancellationToken, Task<VKResult>> action,
        VKResilienceContext context,
        CancellationToken cancellationToken = default) =>
        PollyPolicyExecutionHelper.ExecuteAsync(_standalonePipeline.Value, action, context, cancellationToken);

    private ResiliencePipeline<VKResult> BuildStandalonePipeline()
    {
        ResiliencePipelineBuilder<VKResult> builder = new()
        {
            TimeProvider = _timeProvider
        };
        Configure(builder);
        return builder.Build();
    }

    private void RecordFailureOutcome(
        string effectiveKey,
        VKCircuitState stateBefore,
        TimeSpan elapsed,
        string failureReason,
        VKResilienceContext context)
    {
        TimeSpan? effectiveCooldown = context.RetryAfter ?? _durationOfBreak;
        _circuitBreaker.RecordOutcome(
            effectiveKey,
            isSuccess: false,
            elapsed: elapsed,
            failureReason: failureReason,
            cooldownDuration: effectiveCooldown,
            minimumThroughput: _minimumThroughput,
            failureRatio: _failureRatio);

        if (stateBefore != VKCircuitState.Open &&
            _circuitBreaker.GetState(effectiveKey) == VKCircuitState.Open)
        {
            _onBreak?.Invoke(effectiveKey, effectiveCooldown ?? TimeSpan.Zero, context);
        }
    }

    private string ResolveKey(VKResilienceContext context)
    {
        string? selected = _keySelector?.Invoke(context);
        return string.IsNullOrWhiteSpace(selected) ? _key : selected;
    }

    private sealed class CircuitBreakerStrategy(CircuitBreakerResiliencePolicy owner) : ResilienceStrategy<VKResult>
    {
        protected override async ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
            ResilienceContext context,
            TState state)
        {
            VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(context);
            PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);
            string effectiveKey = owner.ResolveKey(vkContext);

            if (!owner._circuitBreaker.IsAllowed(effectiveKey, owner._halfOpenPermittedCalls))
            {
                VKCircuitState rejectedState = owner._circuitBreaker.GetState(effectiveKey);
                VKError rejectionError = rejectedState == VKCircuitState.Isolated
                    ? VKResilienceErrors.CircuitBreakerIsolated
                    : VKResilienceErrors.CircuitBreakerOpen;
                return Outcome.FromResult(adapter.CreateFailure(rejectionError));
            }

            VKCircuitState stateBefore = owner._circuitBreaker.GetState(effectiveKey);
            long startTimestamp = owner._timeProvider.GetTimestamp();
            bool outcomeRecorded = false;
            bool succeeded = false;
            Action<string> midStreamCallback = reason =>
            {
                TimeSpan streamElapsed = owner._timeProvider.GetElapsedTime(startTimestamp);
                VKCircuitState currentState = owner._circuitBreaker.GetState(effectiveKey);
                owner.RecordFailureOutcome(effectiveKey, currentState, streamElapsed, reason, vkContext);
            };

            try
            {
                vkContext.MidStreamFailureCallback += midStreamCallback;

                // [CS.03] ConfigureAwait(false)
                Outcome<VKResult> outcome = await callback(context, state).ConfigureAwait(false);
                TimeSpan elapsed = owner._timeProvider.GetElapsedTime(startTimestamp);

                if (outcome.Exception is OperationCanceledException &&
                    (ResilienceContextKeys.IsCallerCanceled(context) || context.CancellationToken.IsCancellationRequested))
                {
                    return outcome;
                }

                if (outcome.Exception is { } ex)
                {
                    owner.RecordFailureOutcome(effectiveKey, stateBefore, elapsed, ex.Message, vkContext);
                    outcomeRecorded = true;
                    return outcome;
                }

                if (outcome.Result is { IsSuccess: true })
                {
                    owner._circuitBreaker.RecordOutcome(
                        effectiveKey,
                        isSuccess: true,
                        elapsed: elapsed,
                        minimumThroughput: owner._minimumThroughput,
                        failureRatio: owner._failureRatio);
                    outcomeRecorded = true;
                    succeeded = true;

                    if ((stateBefore == VKCircuitState.HalfOpen || stateBefore == VKCircuitState.Open) &&
                        owner._circuitBreaker.GetState(effectiveKey) == VKCircuitState.Closed)
                    {
                        owner._onReset?.Invoke(effectiveKey, vkContext);
                    }
                }
                else if (outcome.Result is { IsFailure: true } failureResult)
                {
                    owner.RecordFailureOutcome(effectiveKey, stateBefore, elapsed, failureResult.FirstError.Description, vkContext);
                    outcomeRecorded = true;
                }

                return outcome;
            }
            catch (OperationCanceledException) when (ResilienceContextKeys.IsCallerCanceled(context) || context.CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                TimeSpan elapsed = owner._timeProvider.GetElapsedTime(startTimestamp);
                owner.RecordFailureOutcome(effectiveKey, stateBefore, elapsed, ex.Message, vkContext);
                outcomeRecorded = true;
                throw;
            }
            finally
            {
                if (!succeeded)
                {
                    vkContext.MidStreamFailureCallback -= midStreamCallback;
                }

                if (!outcomeRecorded)
                {
                    owner._circuitBreaker.ReleaseHalfOpenProbe(effectiveKey);
                }
            }
        }
    }
}
