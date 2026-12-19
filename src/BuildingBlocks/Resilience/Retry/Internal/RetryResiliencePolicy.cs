using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Retry;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.Retry.Internal;

// [AP.01] sealed
internal sealed class RetryResiliencePolicy : IVKResiliencePolicy, IPollyStrategyContributor
{
    private static readonly TimeSpan s_defaultInitialDelay = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan s_defaultMaxDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_maxPollyDelay = TimeSpan.FromDays(1);
    private static long s_nextInstanceId;

    private readonly int _maxRetries;
    private readonly TimeSpan _initialDelay;
    private readonly double _backoffMultiplier;
    private readonly bool _useJitter;
    private readonly VKRetryBackoffType? _backoffType;
    private readonly TimeSpan _effectiveMaxDelay;
    private readonly Func<VKError, bool>? _shouldRetry;
    private readonly Action<int, TimeSpan, VKError, VKResilienceContext>? _onRetry;
    private readonly Func<int, VKError, TimeSpan?>? _delayGenerator;
    private readonly IVKRetryBudget? _retryBudget;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger? _logger;
    private readonly bool _skipPermanentErrors;
    private readonly ResiliencePropertyKey<StrongBox<bool>> _budgetExhaustedKey;
    private readonly Lazy<ResiliencePipeline<VKResult>> _standalonePipeline;

    public VKResilienceMetadata Metadata { get; }

    public RetryResiliencePolicy(
        int maxRetries,
        TimeSpan? initialDelay,
        double backoffMultiplier,
        bool useJitter,
        Func<VKError, bool>? shouldRetry,
        Action<int, TimeSpan, VKError, VKResilienceContext>? onRetry,
        int order = 200,
        VKRetryBackoffType? backoffType = null,
        TimeSpan? maxDelay = null,
        Func<int, VKError, TimeSpan?>? delayGenerator = null,
        IVKRetryBudget? retryBudget = null,
        TimeProvider? timeProvider = null,
        ILogger? logger = null,
        bool skipPermanentErrors = true)
    {
        _maxRetries = Math.Max(0, maxRetries);
        _initialDelay = initialDelay ?? s_defaultInitialDelay;
        _backoffMultiplier = backoffMultiplier;
        _useJitter = useJitter;
        _backoffType = backoffType;

        TimeSpan resolvedMaxDelay = maxDelay ?? s_defaultMaxDelay;
        _effectiveMaxDelay = resolvedMaxDelay < TimeSpan.Zero ? TimeSpan.Zero : resolvedMaxDelay;

        _shouldRetry = shouldRetry;
        _onRetry = onRetry;
        _delayGenerator = delayGenerator;
        _retryBudget = retryBudget;
        // [CS.06] injected time source
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger;
        _skipPermanentErrors = skipPermanentErrors;

        long instanceId = Interlocked.Increment(ref s_nextInstanceId);
        _budgetExhaustedKey = new ResiliencePropertyKey<StrongBox<bool>>($"VK.Resilience.RetryBudgetExhausted.{instanceId}");

        Metadata = new VKResilienceMetadata
        {
            StrategyName = "Retry",
            Order = order,
            Description = $"MaxRetries: {_maxRetries}, InitialDelay: {_initialDelay.TotalMilliseconds}ms, Backoff: {_backoffType?.ToString() ?? "Default"}, Jitter: {_useJitter}"
        };

        _standalonePipeline = new Lazy<ResiliencePipeline<VKResult>>(BuildStandalonePipeline);
    }

    public void Configure(ResiliencePipelineBuilder<VKResult> builder)
    {
        VKGuard.NotNull(builder);

        if (_retryBudget is not null)
        {
            builder.AddStrategy(_ => new RetryBudgetStrategy(_retryBudget, _budgetExhaustedKey));
        }

        builder.AddStrategy(_ => new RetryOutcomeStrategy(this));

        if (_maxRetries <= 0)
        {
            builder.AddStrategy(_ => new AttemptCounterStrategy());
            return;
        }

        TimeSpan pollyDelay = ClampDelay(_initialDelay, s_maxPollyDelay);
        TimeSpan pollyMaxDelay = ClampDelay(_effectiveMaxDelay, s_maxPollyDelay);

        builder.AddRetry(new RetryStrategyOptions<VKResult>
        {
            MaxRetryAttempts = _maxRetries,
            Delay = pollyDelay,
            MaxDelay = pollyMaxDelay,
            BackoffType = MapBackoffType(_backoffType),
            UseJitter = _useJitter || _backoffType == VKRetryBackoffType.DecorrelatedJitter,
            ShouldHandle = args =>
            {
                if (args.Outcome.Exception is OperationCanceledException &&
                    (args.Context.CancellationToken.IsCancellationRequested || ResilienceContextKeys.IsCallerCanceled(args.Context)))
                {
                    return new ValueTask<bool>(false);
                }

                VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                if (!vkContext.IsIdempotent || vkContext.HasExceededMaxTotalAttempts)
                {
                    return new ValueTask<bool>(false);
                }

                if (args.Outcome.Exception is null &&
                    (args.Outcome.Result is not { } outcomeResult || outcomeResult.IsSuccess))
                {
                    return new ValueTask<bool>(false);
                }

                VKError error = ExtractError(args.Outcome);
                if (ShouldStopRetry(error, _shouldRetry, _skipPermanentErrors))
                {
                    return new ValueTask<bool>(false);
                }

                if (args.AttemptNumber < _maxRetries &&
                    _retryBudget is not null &&
                    !_retryBudget.TryAcquireRetryPermit(vkContext.OperationKey))
                {
                    if (args.Context.Properties.TryGetValue(_budgetExhaustedKey, out StrongBox<bool>? exhaustedBox))
                    {
                        exhaustedBox.Value = true;
                    }

                    return new ValueTask<bool>(false);
                }

                return new ValueTask<bool>(true);
            },
            DelayGenerator = args =>
            {
                VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                VKError error = ExtractError(args.Outcome);
                TimeSpan? customDelay = _delayGenerator?.Invoke(args.AttemptNumber + 1, error);

                if (!customDelay.HasValue && vkContext.RetryAfter is { } retryAfter)
                {
                    vkContext.RetryAfter = null;
                    customDelay = retryAfter;
                }

                if (!customDelay.HasValue)
                {
                    TryGetRetryAfterDelay(error.Metadata, out customDelay);
                }

                if (!customDelay.HasValue && args.Outcome.Exception is { } ex)
                {
                    TryGetRetryAfterDelay(ex.Data, out customDelay);
                }

                if (customDelay.HasValue)
                {
                    return new ValueTask<TimeSpan?>(ClampDelay(customDelay.Value, _effectiveMaxDelay));
                }

                if (_backoffType is null or VKRetryBackoffType.Exponential &&
                    Math.Abs(_backoffMultiplier - 2.0) > 1e-6)
                {
                    double baseMs = Math.Max(0, _initialDelay.TotalMilliseconds);
                    double maxMs = Math.Max(0, _effectiveMaxDelay.TotalMilliseconds);
                    double computedMs = baseMs * Math.Pow(_backoffMultiplier, args.AttemptNumber);
                    double clampedMs = double.IsNaN(computedMs) ? maxMs : Math.Clamp(computedMs, 0, maxMs);
                    if (_useJitter)
                    {
                        clampedMs = (0.5 + (Random.Shared.NextDouble() * 0.5)) * clampedMs;
                    }

                    return new ValueTask<TimeSpan?>(TimeSpan.FromMilliseconds(clampedMs));
                }

                return new ValueTask<TimeSpan?>((TimeSpan?)null);
            },
            OnRetry = args =>
            {
                int attempt = args.AttemptNumber + 1;
                VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                VKError error = ExtractError(args.Outcome);
                ResilienceDiagnostics.RecordRetryAttempt("retry", attempt);
                _logger?.LogRetryAttempt(
                    attempt,
                    args.RetryDelay.TotalMilliseconds,
                    error.Code,
                    vkContext.TraceId ?? Activity.Current?.TraceId.ToString());
                _onRetry?.Invoke(attempt, args.RetryDelay, error, vkContext);
                return ValueTask.CompletedTask;
            }
        });

        builder.AddStrategy(_ => new AttemptCounterStrategy());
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

    private sealed class AttemptCounterStrategy : ResilienceStrategy<VKResult>
    {
        protected override ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
            ResilienceContext context,
            TState state)
        {
            VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(context);
            vkContext.IncrementAttempts();
            return callback(context, state);
        }
    }

    private sealed class RetryOutcomeStrategy(RetryResiliencePolicy owner) : ResilienceStrategy<VKResult>
    {
        protected override async ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
            ResilienceContext context,
            TState state)
        {
            PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);

            try
            {
                // [CS.03] ConfigureAwait(false)
                Outcome<VKResult> outcome = await callback(context, state).ConfigureAwait(false);
                if (outcome.Exception is OperationCanceledException)
                {
                    return outcome;
                }

                if (owner._retryBudget is not null &&
                    context.Properties.TryGetValue(owner._budgetExhaustedKey, out StrongBox<bool>? exhaustedBox) &&
                    exhaustedBox.Value)
                {
                    return outcome;
                }

                if (outcome.Exception is { } ex)
                {
                    ResilienceDiagnostics.RecordStrategyExecution("retry", false);
                    return Outcome.FromResult(adapter.CreateFailure(VKResilienceErrors.CreateRetryExhausted(ex.Message)));
                }

                ResilienceDiagnostics.RecordStrategyExecution("retry", outcome.Result?.IsSuccess == true);
                return outcome;
            }
            catch (OperationCanceledException) when (ResilienceContextKeys.IsCallerCanceled(context) || context.CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (owner._retryBudget is not null &&
                    context.Properties.TryGetValue(owner._budgetExhaustedKey, out StrongBox<bool>? exhaustedBox) &&
                    exhaustedBox.Value)
                {
                    return Outcome.FromException<VKResult>(ex);
                }

                ResilienceDiagnostics.RecordStrategyExecution("retry", false);
                return Outcome.FromResult(adapter.CreateFailure(VKResilienceErrors.CreateRetryExhausted(ex.Message)));
            }
        }
    }

    private static DelayBackoffType MapBackoffType(VKRetryBackoffType? backoffType) => backoffType switch
    {
        VKRetryBackoffType.Constant => DelayBackoffType.Constant,
        VKRetryBackoffType.Linear => DelayBackoffType.Linear,
        _ => DelayBackoffType.Exponential
    };

    private static TimeSpan ClampDelay(TimeSpan delay, TimeSpan maxDelay)
    {
        if (delay <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return delay > maxDelay ? maxDelay : delay;
    }

    private static VKError ExtractError(Outcome<VKResult> outcome)
    {
        if (outcome.Exception is { } ex)
        {
            return VKResilienceErrors.CreateExecutionFailed(ex.Message);
        }

        if (outcome.Result is { IsFailure: true } result)
        {
            return result.FirstError;
        }

        return VKError.None;
    }

    private static bool ShouldStopRetry(VKError error, Func<VKError, bool>? shouldRetry, bool skipPermanentErrors)
    {
        if (shouldRetry is not null)
        {
            return !shouldRetry(error);
        }

        return skipPermanentErrors && IsPermanentError(error);
    }

    private static bool IsPermanentError(VKError error) => error.Type switch
    {
        VKErrorType.Validation => true,
        VKErrorType.Unauthorized => true,
        VKErrorType.Forbidden => true,
        VKErrorType.NotFound => true,
        VKErrorType.Conflict => true,
        _ => false
    };

    private bool TryGetRetryAfterDelay(IReadOnlyDictionary<string, object>? metadata, out TimeSpan? delay)
    {
        if (metadata is null || metadata.Count == 0)
        {
            delay = null;
            return false;
        }

        metadata.TryGetValue("RetryAfterMs", out object? msObj);
        if (!metadata.TryGetValue("RetryAfter", out object? raObj))
        {
            metadata.TryGetValue("Retry-After", out raObj);
        }

        return TryParseRetryAfterValues(msObj, raObj, out delay);
    }

    private bool TryGetRetryAfterDelay(IDictionary? data, out TimeSpan? delay)
    {
        if (data is null || data.Count == 0)
        {
            delay = null;
            return false;
        }

        object? msObj = data.Contains("RetryAfterMs") ? data["RetryAfterMs"] : null;
        object? raObj = data.Contains("RetryAfter")
            ? data["RetryAfter"]
            : (data.Contains("Retry-After") ? data["Retry-After"] : null);

        return TryParseRetryAfterValues(msObj, raObj, out delay);
    }

    private bool TryParseRetryAfterValues(object? msObj, object? raObj, out TimeSpan? delay)
    {
        if (msObj is not null && TryConvertToMilliseconds(msObj, out double ms))
        {
            delay = TimeSpan.FromMilliseconds(ms);
            return true;
        }

        if (raObj is not null && TryConvertRetryAfterValue(raObj, out TimeSpan parsedDelay))
        {
            delay = parsedDelay;
            return true;
        }

        delay = null;
        return false;
    }

    private bool TryConvertRetryAfterValue(object? rawValue, out TimeSpan parsedDelay)
    {
        switch (rawValue)
        {
            case TimeSpan ts:
                parsedDelay = ts;
                return true;

            case DateTimeOffset dto:
                // [CS.06] TimeProvider injected
                parsedDelay = dto - _timeProvider.GetUtcNow();
                return true;

            case int seconds:
                parsedDelay = TimeSpan.FromSeconds(seconds);
                return true;

            case long secondsLong:
                parsedDelay = TimeSpan.FromSeconds(secondsLong);
                return true;

            case double secondsDouble when !double.IsNaN(secondsDouble) && !double.IsInfinity(secondsDouble):
                parsedDelay = TimeSpan.FromSeconds(secondsDouble);
                return true;

            case string text when !string.IsNullOrWhiteSpace(text):
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double numericSeconds)
                    && !double.IsNaN(numericSeconds) && !double.IsInfinity(numericSeconds))
                {
                    parsedDelay = TimeSpan.FromSeconds(numericSeconds);
                    return true;
                }

                if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out TimeSpan tsParsed))
                {
                    parsedDelay = tsParsed;
                    return true;
                }

                if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset dtoParsed))
                {
                    // [CS.06] TimeProvider injected
                    parsedDelay = dtoParsed - _timeProvider.GetUtcNow();
                    return true;
                }

                break;
        }

        parsedDelay = TimeSpan.Zero;
        return false;
    }

    private static bool TryConvertToMilliseconds(object? rawValue, out double ms)
    {
        switch (rawValue)
        {
            case double d when !double.IsNaN(d) && !double.IsInfinity(d):
                ms = d;
                return true;
            case int i:
                ms = i;
                return true;
            case long l:
                ms = l;
                return true;
            case float f when !float.IsNaN(f) && !float.IsInfinity(f):
                ms = f;
                return true;
            case string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                && !double.IsNaN(parsed) && !double.IsInfinity(parsed):
                ms = parsed;
                return true;
            default:
                ms = 0;
                return false;
        }
    }
}
