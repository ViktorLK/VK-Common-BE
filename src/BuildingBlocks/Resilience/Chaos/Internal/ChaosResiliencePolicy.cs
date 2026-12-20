using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Simmy;
using Polly.Simmy.Fault;
using Polly.Simmy.Latency;
using Polly.Simmy.Outcomes;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.Chaos.Internal;

// [AP.01] sealed
internal sealed class ChaosResiliencePolicy : IVKResiliencePolicy, IPollyStrategyContributor
{
    private readonly TimeProvider _timeProvider;
    private readonly Func<double> _randomProvider;
    private readonly ILogger? _logger;
    private readonly Lazy<ResiliencePipeline<VKResult>> _standalonePipeline;

    public double InjectionRate { get; }
    public TimeSpan? InjectedLatency { get; }
    public Func<VKResilienceContext, Exception?>? ExceptionGenerator { get; }
    public Func<VKResilienceContext, VKError?>? ErrorGenerator { get; }

    public VKResilienceMetadata Metadata { get; }

    public ChaosResiliencePolicy(
        double injectionRate,
        TimeSpan? injectedLatency = null,
        Func<VKResilienceContext, Exception?>? exceptionGenerator = null,
        Func<VKResilienceContext, VKError?>? errorGenerator = null,
        TimeProvider? timeProvider = null,
        Func<double>? randomProvider = null,
        ILogger? logger = null,
        int order = 900)
    {
        // [AP.01] boundary guard
        InjectionRate = VKGuard.InRange(injectionRate, 0.0, 1.0);
        InjectedLatency = injectedLatency;
        ExceptionGenerator = exceptionGenerator;
        ErrorGenerator = errorGenerator;
        // [CS.06] injected time source
        _timeProvider = timeProvider ?? TimeProvider.System;
        _randomProvider = randomProvider ?? (static () => Random.Shared.NextDouble());
        _logger = logger;

        Metadata = new VKResilienceMetadata
        {
            StrategyName = "Chaos",
            Order = order,
            Description = $"InjectionRate: {InjectionRate:P0}, Latency: {InjectedLatency?.TotalMilliseconds ?? 0}ms"
        };

        _standalonePipeline = new Lazy<ResiliencePipeline<VKResult>>(BuildStandalonePipeline);
    }

    public void Configure(ResiliencePipelineBuilder<VKResult> builder)
    {
        VKGuard.NotNull(builder);

        if (InjectionRate <= 0.0)
        {
            return;
        }

        if (InjectedLatency is { TotalMilliseconds: > 0 } latency)
        {
            builder.AddChaosLatency(new ChaosLatencyStrategyOptions
            {
                InjectionRate = InjectionRate,
                Randomizer = _randomProvider,
                Latency = latency,
                OnLatencyInjected = args =>
                {
                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    // [OR.01] structured logging & diagnostics
                    _logger?.LogChaosInjected("Latency", vkContext.OperationKey, vkContext.TraceId);
                    ResilienceDiagnostics.RecordStrategyExecution("chaos_latency", false);
                    return default;
                }
            });
        }

        if (ExceptionGenerator is not null)
        {
            Func<VKResilienceContext, Exception?> generator = ExceptionGenerator;
            builder.AddChaosFault(new ChaosFaultStrategyOptions
            {
                InjectionRate = InjectionRate,
                Randomizer = _randomProvider,
                FaultGenerator = args =>
                {
                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    return new ValueTask<Exception?>(generator(vkContext));
                },
                OnFaultInjected = args =>
                {
                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    // [OR.01] structured logging & diagnostics
                    _logger?.LogChaosInjected("Exception", vkContext.OperationKey, vkContext.TraceId);
                    ResilienceDiagnostics.RecordStrategyExecution("chaos_exception", false);
                    return default;
                }
            });
        }

        if (ErrorGenerator is not null)
        {
            Func<VKResilienceContext, VKError?> generator = ErrorGenerator;
            builder.AddChaosOutcome(new ChaosOutcomeStrategyOptions<VKResult>
            {
                InjectionRate = InjectionRate,
                Randomizer = _randomProvider,
                OutcomeGenerator = args =>
                {
                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(args.Context);
                    VKError? generatedError = generator(vkContext);
                    Outcome<VKResult>? outcome = generatedError is not null
                        ? Outcome.FromResult(adapter.CreateFailure(generatedError))
                        : null;
                    return new ValueTask<Outcome<VKResult>?>(outcome);
                },
                OnOutcomeInjected = args =>
                {
                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    // [OR.01] structured logging & diagnostics
                    _logger?.LogChaosInjected("Error", vkContext.OperationKey, vkContext.TraceId);
                    ResilienceDiagnostics.RecordStrategyExecution("chaos_error", false);
                    return default;
                }
            });
        }
        else if (InjectedLatency is null && ExceptionGenerator is null)
        {
            // If no latency, exception, or error generator was provided, inject a default fault error
            builder.AddChaosOutcome(new ChaosOutcomeStrategyOptions<VKResult>
            {
                InjectionRate = InjectionRate,
                Randomizer = _randomProvider,
                OutcomeGenerator = args =>
                {
                    PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(args.Context);
                    return new ValueTask<Outcome<VKResult>?>(
                        Outcome.FromResult(adapter.CreateFailure(VKResilienceErrors.ChaosInjectedFault)));
                },
                OnOutcomeInjected = args =>
                {
                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    // [OR.01] structured logging & diagnostics
                    _logger?.LogChaosInjected("Fault", vkContext.OperationKey, vkContext.TraceId);
                    ResilienceDiagnostics.RecordStrategyExecution("chaos_fault", false);
                    return default;
                }
            });
        }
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
}
