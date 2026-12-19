using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.RateLimiting;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.Bulkhead.Internal;

// [AP.01] sealed
internal sealed class BulkheadResiliencePolicy : IVKResiliencePolicy, IPollyStrategyContributor
{
    private static long s_nextInstanceId;

    private readonly string _key;
    private readonly int _maxParallelization;
    private readonly int _maxQueuedCount;
    private readonly TimeSpan? _queueTimeout;
    private readonly Func<VKResilienceContext, string>? _keySelector;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger? _logger;
    private readonly PartitionedRateLimiter<string> _limiter;
    private readonly ResiliencePropertyKey<StrongBox<bool>> _permitAcquiredKey;
    private readonly Lazy<ResiliencePipeline<VKResult>> _standalonePipeline;

    public VKResilienceMetadata Metadata { get; }

    public BulkheadResiliencePolicy(
        string key,
        int maxParallelization,
        int maxQueuedCount,
        TimeSpan? queueTimeout,
        int order = 500,
        Func<VKResilienceContext, string>? keySelector = null,
        TimeProvider? timeProvider = null,
        ILogger? logger = null)
    {
        // [AP.01] boundary guard
        _key = VKGuard.NotNullOrWhiteSpace(key);
        _maxParallelization = Math.Max(1, maxParallelization);
        _maxQueuedCount = Math.Max(0, maxQueuedCount);
        _queueTimeout = queueTimeout;
        _keySelector = keySelector;
        // [CS.06] injected time source
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger;

        long instanceId = Interlocked.Increment(ref s_nextInstanceId);
        _permitAcquiredKey = new ResiliencePropertyKey<StrongBox<bool>>($"VK.Resilience.BulkheadPermitAcquired.{instanceId}");

        _limiter = PartitionedRateLimiter.Create<string, string>(partitionKey =>
            RateLimitPartition.GetConcurrencyLimiter(
                partitionKey,
                _ => new ConcurrencyLimiterOptions
                {
                    PermitLimit = _maxParallelization,
                    QueueLimit = _maxQueuedCount,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                }));

        Metadata = new VKResilienceMetadata
        {
            StrategyName = "Bulkhead",
            Key = _key,
            Order = order,
            Description = $"Key: {_key}, MaxParallelism: {_maxParallelization}, MaxQueued: {_maxQueuedCount}"
        };

        _standalonePipeline = new Lazy<ResiliencePipeline<VKResult>>(BuildStandalonePipeline);
    }

    public void Configure(ResiliencePipelineBuilder<VKResult> builder)
    {
        VKGuard.NotNull(builder);

        builder
            .AddStrategy(_ => new BulkheadOutcomeStrategy(this))
            .AddRateLimiter(new RateLimiterStrategyOptions
            {
                RateLimiter = AcquirePermitAsync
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

    private async ValueTask<RateLimitLease> AcquirePermitAsync(RateLimiterArguments args)
    {
        VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
        string partitionKey = ResolveKey(vkContext);

        RateLimitLease lease;
        if (_maxQueuedCount <= 0)
        {
            lease = await _limiter.AcquireAsync(partitionKey, 1, args.Context.CancellationToken).ConfigureAwait(false);
        }
        else
        {
            TimeSpan effectiveQueueTimeout = _queueTimeout ?? TimeSpan.FromSeconds(10);
            if (effectiveQueueTimeout <= TimeSpan.Zero)
            {
                lease = _limiter.AttemptAcquire(partitionKey, 1);
            }
            else
            {
                // Timeout applies only while waiting in the queue, not during user action execution.
                using var timeoutCts = new CancellationTokenSource(effectiveQueueTimeout, _timeProvider);
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                    args.Context.CancellationToken,
                    timeoutCts.Token);

                lease = await _limiter.AcquireAsync(partitionKey, 1, linkedCts.Token).ConfigureAwait(false);
            }
        }

        if (lease.IsAcquired &&
            args.Context.Properties.TryGetValue(_permitAcquiredKey, out StrongBox<bool>? permitBox))
        {
            permitBox.Value = true;
            ResilienceDiagnostics.RecordStrategyExecution("bulkhead", true);
        }

        return lease;
    }

    private string ResolveKey(VKResilienceContext context)
    {
        string? selected = _keySelector?.Invoke(context);
        return string.IsNullOrWhiteSpace(selected) ? _key : selected;
    }

    private VKResult RecordRejection(string effectiveKey, VKResilienceContext context, PollyResultAdapter adapter)
    {
        // [OR.01] structured diagnostics & logging
        ResilienceDiagnostics.RecordStrategyExecution("bulkhead", false);
        ResilienceDiagnostics.RecordRejection("bulkhead", effectiveKey);
        _logger?.LogBulkheadRejected(effectiveKey, context.TraceId ?? Activity.Current?.TraceId.ToString());
        // [CS.01] Result failure
        return adapter.CreateFailure(VKResilienceErrors.BulkheadExceeded);
    }

    private sealed class BulkheadOutcomeStrategy(BulkheadResiliencePolicy owner) : ResilienceStrategy<VKResult>
    {
        protected override async ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
            ResilienceContext context,
            TState state)
        {
            VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(context);
            PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);
            string effectiveKey = owner.ResolveKey(vkContext);

            StrongBox<bool> permitBox = new(false);
            context.Properties.Set(owner._permitAcquiredKey, permitBox);

            try
            {
                // [CS.03] ConfigureAwait(false)
                Outcome<VKResult> outcome = await callback(context, state).ConfigureAwait(false);
                if (outcome.Exception is RateLimiterRejectedException)
                {
                    return Outcome.FromResult(owner.RecordRejection(effectiveKey, vkContext, adapter));
                }

                if (outcome.Exception is OperationCanceledException &&
                    !permitBox.Value &&
                    !ResilienceContextKeys.IsCallerCanceled(context) &&
                    !context.CancellationToken.IsCancellationRequested)
                {
                    return Outcome.FromResult(owner.RecordRejection(effectiveKey, vkContext, adapter));
                }

                return outcome;
            }
            catch (RateLimiterRejectedException)
            {
                return Outcome.FromResult(owner.RecordRejection(effectiveKey, vkContext, adapter));
            }
            catch (OperationCanceledException) when (!permitBox.Value && !ResilienceContextKeys.IsCallerCanceled(context) && !context.CancellationToken.IsCancellationRequested)
            {
                return Outcome.FromResult(owner.RecordRejection(effectiveKey, vkContext, adapter));
            }
        }
    }
}
