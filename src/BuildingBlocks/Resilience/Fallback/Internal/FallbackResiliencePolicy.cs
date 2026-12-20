using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Fallback;
using VK.Blocks.Core;
using VK.Blocks.Resilience.Common.Internal;
using VK.Blocks.Resilience.Diagnostics.Internal;

namespace VK.Blocks.Resilience.Fallback.Internal;

// [AP.01] sealed
internal sealed class FallbackResiliencePolicy : IVKResiliencePolicy, IPollyStrategyContributor
{
    private static long s_nextInstanceId;

    private readonly Func<VKError, VKResilienceContext, CancellationToken, Task<object?>>? _boxedResultFallback;
    private readonly Func<VKError, VKResilienceContext, CancellationToken, Task<VKResult>>? _voidFallback;
    private readonly Func<VKError, bool>? _shouldHandle;
    private readonly Action<VKError, VKResilienceContext>? _onFallback;
    private readonly ILogger? _logger;
    private readonly ResiliencePropertyKey<StrongBox<bool>> _fallbackInvokedKey;
    private readonly Lazy<ResiliencePipeline<VKResult>> _standalonePipeline;

    public VKResilienceMetadata Metadata { get; }

    public FallbackResiliencePolicy(
        Func<VKError, VKResilienceContext, CancellationToken, Task<object?>>? boxedResultFallback,
        Func<VKError, VKResilienceContext, CancellationToken, Task<VKResult>>? voidFallback,
        Func<VKError, bool>? shouldHandle = null,
        Action<VKError, VKResilienceContext>? onFallback = null,
        ILogger? logger = null,
        int order = 10)
    {
        // [AP.01] boundary guard
        VKGuard.Against(
            boxedResultFallback is null && voidFallback is null,
            "At least one fallback delegate must be provided.");

        _boxedResultFallback = boxedResultFallback;
        _voidFallback = voidFallback;
        _shouldHandle = shouldHandle;
        _onFallback = onFallback;
        _logger = logger;

        long instanceId = Interlocked.Increment(ref s_nextInstanceId);
        _fallbackInvokedKey = new ResiliencePropertyKey<StrongBox<bool>>($"VK.Resilience.FallbackInvoked.{instanceId}");

        Metadata = new VKResilienceMetadata
        {
            StrategyName = "Fallback",
            Order = order,
            Description = "Graceful fallback execution policy"
        };

        _standalonePipeline = new Lazy<ResiliencePipeline<VKResult>>(BuildStandalonePipeline);
    }

    public void Configure(ResiliencePipelineBuilder<VKResult> builder)
    {
        VKGuard.NotNull(builder);

        builder
            .AddStrategy(_ => new FallbackOutcomeStrategy(this))
            .AddFallback(new FallbackStrategyOptions<VKResult>
            {
                ShouldHandle = args =>
                {
                    if (args.Outcome.Exception is OperationCanceledException &&
                        (args.Context.CancellationToken.IsCancellationRequested || ResilienceContextKeys.IsCallerCanceled(args.Context)))
                    {
                        return new ValueTask<bool>(false);
                    }

                    if (args.Outcome.Exception is null && args.Outcome.Result is { IsSuccess: true })
                    {
                        return new ValueTask<bool>(false);
                    }

                    PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(args.Context);
                    bool hasFallback = adapter.IsTyped
                        ? _boxedResultFallback is not null
                        : _voidFallback is not null || _boxedResultFallback is not null;

                    if (!hasFallback)
                    {
                        return new ValueTask<bool>(false);
                    }

                    VKError error = ExtractOutcomeError(args.Outcome);
                    return new ValueTask<bool>(_shouldHandle is null || _shouldHandle(error));
                },
                OnFallback = args =>
                {
                    if (args.Context.Properties.TryGetValue(_fallbackInvokedKey, out StrongBox<bool>? invokedBox))
                    {
                        invokedBox.Value = true;
                    }

                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    VKError error = ExtractOutcomeError(args.Outcome);
                    _onFallback?.Invoke(error, vkContext);
                    // [OR.01] structured logging
                    _logger?.LogFallbackExecuted(vkContext.OperationKey, error.Code, vkContext.TraceId);
                    return default;
                },
                FallbackAction = async args =>
                {
                    VKResilienceContext vkContext = ResilienceContextKeys.GetVKContext(args.Context);
                    PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(args.Context);
                    VKError error = ExtractOutcomeError(args.Outcome);

                    try
                    {
                        VKResult? fallbackResult = await InvokeFallbackAsync(
                            error,
                            vkContext,
                            args.Context.CancellationToken,
                            adapter).ConfigureAwait(false);

                        if (fallbackResult is not null)
                        {
                            ResilienceDiagnostics.RecordStrategyExecution("fallback_secondary", fallbackResult.IsSuccess);
                            return Outcome.FromResult(fallbackResult);
                        }

                        if (args.Outcome.Exception is null && args.Outcome.Result is not null)
                        {
                            return Outcome.FromResult(args.Outcome.Result);
                        }

                        return Outcome.FromResult(adapter.CreateFailure(error));
                    }
                    catch (OperationCanceledException) when (args.Context.CancellationToken.IsCancellationRequested || ResilienceContextKeys.IsCallerCanceled(args.Context))
                    {
                        throw;
                    }
                    catch (Exception fallbackEx)
                    {
                        ResilienceDiagnostics.RecordStrategyExecution("fallback_secondary", false);
                        // [CS.01] Result failure
                        return Outcome.FromResult(adapter.CreateFailure(VKResilienceErrors.CreateFallbackFailed(fallbackEx.Message)));
                    }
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

    private async Task<VKResult?> InvokeFallbackAsync(
        VKError error,
        VKResilienceContext context,
        CancellationToken cancellationToken,
        PollyResultAdapter adapter)
    {
        if (!adapter.IsTyped && _voidFallback is not null)
        {
            return await _voidFallback(error, context, cancellationToken).ConfigureAwait(false);
        }

        if (_boxedResultFallback is not null)
        {
            object? boxed = await _boxedResultFallback(error, context, cancellationToken).ConfigureAwait(false);
            return adapter.UnwrapFallbackResult(boxed);
        }

        return null;
    }

    private static VKError ExtractOutcomeError(Outcome<VKResult> outcome) =>
        outcome.Exception switch
        {
            VKResilienceRejectedException rejected => rejected.Error,
            { } ex => VKResilienceErrors.CreateExecutionFailed(ex.Message),
            null when outcome.Result is not null => outcome.Result.FirstError,
            _ => VKResilienceErrors.ExecutionFailed
        };

    private sealed class FallbackOutcomeStrategy(FallbackResiliencePolicy owner) : ResilienceStrategy<VKResult>
    {
        protected override async ValueTask<Outcome<VKResult>> ExecuteCore<TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<VKResult>>> callback,
            ResilienceContext context,
            TState state)
        {
            PollyResultAdapter adapter = ResilienceContextKeys.GetResultAdapter(context);
            StrongBox<bool> invokedBox = new(false);
            context.Properties.Set(owner._fallbackInvokedKey, invokedBox);

            try
            {
                // [CS.03] ConfigureAwait(false)
                Outcome<VKResult> outcome = await callback(context, state).ConfigureAwait(false);
                if (outcome.Exception is OperationCanceledException)
                {
                    return outcome;
                }

                if (outcome.Exception is VKResilienceRejectedException rejected)
                {
                    return Outcome.FromResult(adapter.CreateFailure(rejected.Error));
                }

                if (outcome.Exception is { } ex)
                {
                    return Outcome.FromResult(adapter.CreateFailure(VKResilienceErrors.CreateExecutionFailed(ex.Message)));
                }

                if (!invokedBox.Value && outcome.Result is { IsSuccess: true })
                {
                    ResilienceDiagnostics.RecordStrategyExecution("fallback_primary", true);
                }

                return outcome;
            }
            catch (OperationCanceledException) when (ResilienceContextKeys.IsCallerCanceled(context) || context.CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (VKResilienceRejectedException ex)
            {
                return Outcome.FromResult(adapter.CreateFailure(ex.Error));
            }
            catch (Exception ex)
            {
                return Outcome.FromResult(adapter.CreateFailure(VKResilienceErrors.CreateExecutionFailed(ex.Message)));
            }
        }
    }
}
