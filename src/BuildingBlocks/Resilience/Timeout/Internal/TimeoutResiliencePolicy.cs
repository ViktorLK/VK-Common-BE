using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Timeout;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.Timeout.Internal;

// [AP.01] sealed
internal sealed class TimeoutResiliencePolicy : IVKResiliencePolicy, IPollyStrategyContributor
{
    private static readonly TimeSpan s_minPollyTimeout = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan s_maxPollyTimeout = TimeSpan.FromDays(1);

    private readonly TimeSpan _timeout;
    private readonly Action<TimeSpan, VKResilienceContext>? _onTimeout;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger? _logger;
    private readonly Lazy<ResiliencePipeline<VKResult>> _standalonePipeline;

    public VKResilienceMetadata Metadata { get; }

    public TimeoutResiliencePolicy(
        TimeSpan timeout,
        Action<TimeSpan, VKResilienceContext>? onTimeout = null,
        TimeProvider? timeProvider = null,
        ILogger? logger = null,
        int order = 100,
        string strategyName = "Timeout")
    {
        _timeout = timeout;
        _onTimeout = onTimeout;
        // [CS.06] injected time source
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger;

        Metadata = new VKResilienceMetadata
        {
            StrategyName = VKGuard.NotNullOrWhiteSpace(strategyName),
            Order = order,
            Description = $"Timeout: {_timeout.TotalSeconds}s"
        };

        _standalonePipeline = new Lazy<ResiliencePipeline<VKResult>>(BuildStandalonePipeline);
    }

    public void Configure(ResiliencePipelineBuilder<VKResult> builder)
    {
        VKGuard.NotNull(builder);

        if (_timeout <= TimeSpan.Zero)
        {
            builder.AddStrategy(_ => new ImmediateTimeoutStrategy(this));
            return;
        }

        // Polly TimeoutStrategyOptions.Timeout validates [10ms, 24h]; use TimeoutGenerator outside that range.
        TimeoutStrategyOptions timeoutOptions = _timeout >= s_minPollyTimeout && _timeout <= s_maxPollyTimeout
            ? new TimeoutStrategyOptions { Timeout = _timeout }
            : new TimeoutStrategyOptions { TimeoutGenerator = _ => new ValueTask<TimeSpan>(_timeout) };

        builder
            .AddStrategy(_ => new TimeoutOutcomeStrategy(this))
            .AddTimeout(timeoutOptions);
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

    private VKResult CreateTimeoutFailure(VKResilienceContext context, PollyResultAdapter adapter)
    {
        // [OR.01] structured diagnostics & logging
        ResilienceDiagnostics.RecordStrategyExecution("timeout", false);
        ResilienceDiagnostics.RecordRejection("timeout");
        _logger?.LogTimeoutTriggered(
            _timeout.TotalMilliseconds,
            context.TraceId ?? Activity.Current?.TraceId.ToString());
        _onTimeout?.Invoke(_timeout, context);
        // [CS.01] Result failure
        return adapter.CreateFailure(VKResilienceErrors.CreateTimeout(_timeout.TotalMilliseconds));
    }

    private sealed class ImmediateTimeoutStrategy(TimeoutResiliencePolicy owner) : ResilienceStrategy<VKResult>
    {
        protected override ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
            ResilienceContext context,
            TState state)
        {
            VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(context);
            PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);
            return new ValueTask<Outcome<VKResult>>(Outcome.FromResult(owner.CreateTimeoutFailure(vkContext, adapter)));
        }
    }

    private sealed class TimeoutOutcomeStrategy(TimeoutResiliencePolicy owner) : ResilienceStrategy<VKResult>
    {
        protected override async ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
            ResilienceContext context,
            TState state)
        {
            VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(context);
            PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);

            try
            {
                // [CS.03] ConfigureAwait(false)
                Outcome<VKResult> outcome = await callback(context, state).ConfigureAwait(false);
                if (outcome.Exception is OperationCanceledException)
                {
                    return outcome;
                }

                if (outcome.Exception is TimeoutRejectedException)
                {
                    return Outcome.FromResult(owner.CreateTimeoutFailure(vkContext, adapter));
                }

                if (outcome.Exception is { } ex)
                {
                    ResilienceDiagnostics.RecordStrategyExecution("timeout", false);
                    return Outcome.FromResult(adapter.CreateFailure(VKResilienceErrors.CreateExecutionFailed(ex.Message)));
                }

                ResilienceDiagnostics.RecordStrategyExecution("timeout", outcome.Result?.IsSuccess == true);
                return outcome;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (TimeoutRejectedException)
            {
                return Outcome.FromResult(owner.CreateTimeoutFailure(vkContext, adapter));
            }
            catch (Exception ex)
            {
                ResilienceDiagnostics.RecordStrategyExecution("timeout", false);
                return Outcome.FromResult(adapter.CreateFailure(VKResilienceErrors.CreateExecutionFailed(ex.Message)));
            }
        }
    }
}
