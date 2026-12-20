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
internal sealed class TokenBucketResiliencePolicy : IVKResiliencePolicy, IPollyStrategyContributor
{
    private readonly string _key;
    private readonly int _tokenLimit;
    private readonly int _permitCount;
    private readonly Func<VKResilienceContext, string>? _keySelector;
    private readonly ILogger? _logger;
    private readonly PartitionedRateLimiter<string> _limiter;
    private readonly Lazy<ResiliencePipeline<VKResult>> _standalonePipeline;

    public VKResilienceMetadata Metadata { get; }

    public TokenBucketResiliencePolicy(
        string key,
        double tokensPerSecond,
        double maxBurstTokens,
        double tokens = 1.0,
        TimeSpan? maxWaitDuration = null,
        int order = 450,
        Func<VKResilienceContext, string>? keySelector = null,
        ILogger? logger = null)
    {
        // [AP.01] boundary guard
        _key = VKGuard.NotNullOrWhiteSpace(key);
        _ = maxWaitDuration;
        _keySelector = keySelector;
        _logger = logger;

        _tokenLimit = Math.Max(1, (int)Math.Ceiling(maxBurstTokens));
        int tokensPerPeriod = Math.Max(1, (int)Math.Ceiling(tokensPerSecond));
        _permitCount = Math.Max(1, (int)Math.Ceiling(tokens));

        _limiter = PartitionedRateLimiter.Create<string, string>(partitionKey =>
            RateLimitPartition.GetTokenBucketLimiter(
                partitionKey,
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = _tokenLimit,
                    TokensPerPeriod = tokensPerPeriod,
                    ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));

        Metadata = new VKResilienceMetadata
        {
            StrategyName = "TokenBucket",
            Key = _key,
            Order = order,
            Description = $"Key: {_key}, Tokens: {tokens}"
        };

        _standalonePipeline = new Lazy<ResiliencePipeline<VKResult>>(BuildStandalonePipeline);
    }

    public void Configure(ResiliencePipelineBuilder<VKResult> builder)
    {
        VKGuard.NotNull(builder);

        builder
            .AddStrategy(_ => new TokenBucketOutcomeStrategy(this))
            .AddRateLimiter(new RateLimiterStrategyOptions
            {
                RateLimiter = args =>
                {
                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    string partitionKey = ResolveKey(vkContext);
                    return _limiter.AcquireAsync(partitionKey, _permitCount, args.Context.CancellationToken);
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
        ResiliencePipelineBuilder<VKResult> builder = new();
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
        ResilienceDiagnostics.RecordStrategyExecution("token_bucket", false);
        ResilienceDiagnostics.RecordRejection("token_bucket", effectiveKey);
        _logger?.LogRateLimitExceeded(effectiveKey, context.TraceId ?? Activity.Current?.TraceId.ToString());
        // [CS.01] Result failure
        return adapter.CreateFailure(VKResilienceErrors.RateLimitExceeded);
    }

    private sealed class TokenBucketOutcomeStrategy(TokenBucketResiliencePolicy owner) : ResilienceStrategy<VKResult>
    {
        protected override async ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
            ResilienceContext context,
            TState state)
        {
            VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(context);
            PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);
            string effectiveKey = owner.ResolveKey(vkContext);

            if (owner._permitCount > owner._tokenLimit)
            {
                return Outcome.FromResult(owner.RecordRejection(effectiveKey, vkContext, adapter));
            }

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
                    ResilienceDiagnostics.RecordStrategyExecution("token_bucket", true);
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
