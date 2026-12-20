using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.RateLimiting;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.RateLimiting.Internal;

// [AP.01] sealed
internal sealed class RateLimiterResiliencePolicy : IVKResiliencePolicy, IPollyStrategyContributor
{
    private readonly string _key;
    private readonly Func<VKResilienceContext, string>? _keySelector;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger? _logger;
    private readonly PartitionedRateLimiter<string> _limiter;
    private readonly Lazy<ResiliencePipeline<VKResult>> _standalonePipeline;

    public VKResilienceMetadata Metadata { get; }

    public RateLimiterResiliencePolicy(
        string key,
        int permitLimit,
        TimeSpan? window,
        int order = 400,
        Func<VKResilienceContext, string>? keySelector = null,
        TimeProvider? timeProvider = null,
        ILogger? logger = null)
    {
        // [AP.01] boundary guard
        _key = VKGuard.NotNullOrWhiteSpace(key);
        _keySelector = keySelector;
        // [CS.06] injected time source
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger;

        int effectivePermitLimit = Math.Max(1, permitLimit);
        TimeSpan effectiveWindow = window is { Ticks: > 0 } w ? w : TimeSpan.FromMinutes(1);

        _limiter = PartitionedRateLimiter.Create<string, string>(partitionKey =>
            RateLimitPartition.GetSlidingWindowLimiter(
                partitionKey,
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = effectivePermitLimit,
                    Window = effectiveWindow,
                    SegmentsPerWindow = 4,
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));

        Metadata = new VKResilienceMetadata
        {
            StrategyName = "RateLimiter",
            Key = _key,
            Order = order,
            Description = $"Key: {_key}, Limit: {effectivePermitLimit}, Window: {effectiveWindow.TotalSeconds}s"
        };

        _standalonePipeline = new Lazy<ResiliencePipeline<VKResult>>(BuildStandalonePipeline);
    }

    public void Configure(ResiliencePipelineBuilder<VKResult> builder)
    {
        VKGuard.NotNull(builder);

        builder
            .AddStrategy(_ => new RateLimiterOutcomeStrategy(this))
            .AddRateLimiter(new RateLimiterStrategyOptions
            {
                RateLimiter = args =>
                {
                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    string partitionKey = ResolveKey(vkContext);
                    return _limiter.AcquireAsync(partitionKey, 1, args.Context.CancellationToken);
                }
            });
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

    private string ResolveKey(VKResilienceContext context)
    {
        string? selected = _keySelector?.Invoke(context);
        return string.IsNullOrWhiteSpace(selected) ? _key : selected;
    }

    private VKResult RecordRejection(string effectiveKey, VKResilienceContext context, PollyResultAdapter adapter)
    {
        // [OR.01] structured diagnostics & logging
        ResilienceDiagnostics.RecordStrategyExecution("rate_limiter", false);
        ResilienceDiagnostics.RecordRejection("rate_limiter", effectiveKey);
        _logger?.LogRateLimitExceeded(effectiveKey, context.TraceId ?? Activity.Current?.TraceId.ToString());
        // [CS.01] Result failure
        return adapter.CreateFailure(VKResilienceErrors.CreateRateLimitExceeded(context.RetryAfter?.TotalMilliseconds));
    }

    private sealed class RateLimiterOutcomeStrategy(RateLimiterResiliencePolicy owner) : ResilienceStrategy<VKResult>
    {
        protected override async ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
            ResilienceContext context,
            TState state)
        {
            VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(context);
            PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);
            string effectiveKey = owner.ResolveKey(vkContext);

            try
            {
                // [CS.03] ConfigureAwait(false)
                Outcome<VKResult> outcome = await callback(context, state).ConfigureAwait(false);
                if (outcome.Exception is RateLimiterRejectedException)
                {
                    return Outcome.FromResult(owner.RecordRejection(effectiveKey, vkContext, adapter));
                }

                if (outcome.Exception is null)
                {
                    ResilienceDiagnostics.RecordStrategyExecution("rate_limiter", true);
                }

                return outcome;
            }
            catch (RateLimiterRejectedException)
            {
                return Outcome.FromResult(owner.RecordRejection(effectiveKey, vkContext, adapter));
            }
        }
    }
}
