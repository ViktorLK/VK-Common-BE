using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Psyche.Pipeline.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche.Pipeline.Internal;

/// <summary>
/// Default implementation of the Psyche pipeline executor.
/// Inherits from <see cref="VKPipelineExecutorBase{TContext, TResponse}"/> and handles the terminal ChatEngine execution.
/// Follows AP.01, CS.01, CS.03, CS.06, and Zero-Reflection architecture.
/// </summary>
internal sealed class DefaultPsychePipelineExecutor : VKPipelineExecutorBase<VKPsycheContext, VKPsycheResponse>, IVKPsychePipelineExecutor
{
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DefaultPsychePipelineExecutor> _logger;

    public DefaultPsychePipelineExecutor(
        IEnumerable<IVKPsychePipelineStage> stages,
        IEnumerable<IVKPsycheMiddleware> middlewares,
        TimeProvider timeProvider,
        ILogger<DefaultPsychePipelineExecutor> logger)
        : base(stages, middlewares)
    {
        _timeProvider = VKGuard.NotNull(timeProvider);
        _logger = VKGuard.NotNull(logger);
    }

    public override async Task<VKResult<VKPsycheResponse>> ExecuteAsync(
        VKPsycheContext context,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        using var activity = PipelineDiagnostics.Source.StartActivity("psyche.pipeline.execute");
        activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.GenAiSystem, "psyche");
        activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.SessionId, context.Request.SessionId.Value.ToString());
        activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.CorrelationId, context.CorrelationId);

        _logger.ExecutionStarted(context.Request.SessionId, context.CorrelationId);
        var startTimestamp = _timeProvider.GetTimestamp();

        var result = await base.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);

        // Inject resolved Token Budget telemetry tags onto pipeline activity
        if (context.TokenBudget is { } budget)
        {
            if (budget.TotalLimit.HasValue)
            {
                activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.BudgetTotalLimit, budget.TotalLimit.Value);
            }
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.BudgetAvailablePrompt, budget.AvailablePromptBudget);
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.BudgetReservedResponse, budget.ReservedResponseTokens);
        }

        var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        PipelineDiagnostics.RecordPipelineExecution(durationMs, result.IsSuccess);

        if (result.IsFailure)
        {
            activity?.SetStatus(ActivityStatusCode.Error, result.FirstError.Description);
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ErrorCode, result.FirstError.Code);
            _logger.ExecutionFailed(
                context.CorrelationId,
                result.FirstError.Code,
                result.FirstError.Description);
            return result;
        }

        activity?.SetStatus(ActivityStatusCode.Ok);
        _logger.ExecutionCompleted(
            context.CorrelationId,
            durationMs);

        return result;
    }

    public async IAsyncEnumerable<VKResult<VKPsycheStreamingChunk>> ExecuteStreamingAsync(
        VKPsycheContext context,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        using var activity = PipelineDiagnostics.Source.StartActivity("psyche.pipeline.execute");
        activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.GenAiSystem, "psyche");
        activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.SessionId, context.Request.SessionId.Value.ToString());
        activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.CorrelationId, context.CorrelationId);

        _logger.ExecutionStarted(context.Request.SessionId, context.CorrelationId);
        var startTimestamp = _timeProvider.GetTimestamp();

        var beforeResult = await ExecuteBeforeStagesAsync(context, cancellationToken).ConfigureAwait(false);
        AttachBudgetTags(activity, context);

        if (beforeResult.IsFailure)
        {
            var failDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            PipelineDiagnostics.RecordPipelineExecution(failDurationMs, false);
            activity?.SetStatus(ActivityStatusCode.Error, beforeResult.FirstError.Description);
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ErrorCode, beforeResult.FirstError.Code);
            _logger.ExecutionFailed(context.CorrelationId, beforeResult.FirstError.Code, beforeResult.FirstError.Description);
            yield return VKResult.Failure<VKPsycheStreamingChunk>(beforeResult.Errors);
            yield break;
        }

        if (CheckAborted(context))
        {
            var abortResult = GetAbortResult(context);
            var abortDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            PipelineDiagnostics.RecordPipelineExecution(abortDurationMs, false);
            activity?.SetStatus(ActivityStatusCode.Error, abortResult.FirstError.Description);
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ErrorCode, abortResult.FirstError.Code);
            _logger.ExecutionFailed(context.CorrelationId, abortResult.FirstError.Code, abortResult.FirstError.Description);
            yield return VKResult.Failure<VKPsycheStreamingChunk>(abortResult.Errors);
            yield break;
        }

        if (CheckCompleted(context))
        {
            var earlyDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            PipelineDiagnostics.RecordPipelineExecution(earlyDurationMs, true);
            activity?.SetStatus(ActivityStatusCode.Ok);
            _logger.ExecutionCompleted(context.CorrelationId, earlyDurationMs);
            yield return VKResult.Success(new VKPsycheStreamingChunk
            {
                Delta = string.Empty,
                Role = VKChatRole.Assistant,
                IsFinal = true,
                FinalResponse = BuildResponse(context)
            });
            yield break;
        }

        if (context.Args<VKStructuredOutputRequest>() is not null)
        {
            var err = VKPipelineErrors.StreamingStructuredOutputNotSupported;
            PipelineDiagnostics.RecordPipelineExecution(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, false);
            activity?.SetStatus(ActivityStatusCode.Error, err.Description);
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ErrorCode, err.Code);
            _logger.ExecutionFailed(context.CorrelationId, err.Code, err.Description);
            yield return VKResult.Failure<VKPsycheStreamingChunk>(err);
            yield break;
        }

        if (context.Services.GetService<IVKChatEngine>() is not { } chatEngine)
        {
            var err = VKPipelineErrors.ChatEngineNotFound;
            PipelineDiagnostics.RecordPipelineExecution(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, false);
            activity?.SetStatus(ActivityStatusCode.Error, err.Description);
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ErrorCode, err.Code);
            _logger.ExecutionFailed(context.CorrelationId, err.Code, err.Description);
            yield return VKResult.Failure<VKPsycheStreamingChunk>(err);
            yield break;
        }

        var chatArgs = EnrichEstimatedTokens(context, context.Args<VKChatArgs>());
        var modelMetadata = context.State<VKAIModelMetadata>();
        var modelId = modelMetadata?.ModelId ?? chatArgs?.ModelId ?? "unknown";

        using var llmActivity = PipelineDiagnostics.Source.StartActivity("psyche.llm.invoke");
        llmActivity?.SetTag(VKPsycheDiagnosticsConstants.Tags.RequestModel, modelId);
        var llmStartTimestamp = _timeProvider.GetTimestamp();

        var contentBuilder = new StringBuilder();
        string? lastModelId = modelId == "unknown" ? null : modelId;
        VKAITokenUsage? lastUsage = null;
        IDictionary<string, object?>? lastMetadata = null;
        VKError[]? streamFailureErrors = null;

        IAsyncEnumerator<VKResult<VKChatStreamingResponse>>? enumerator = null;
        try
        {
            enumerator = chatEngine
                .SendStreamingAsync(context.ResponseBuilder.Messages, chatArgs, cancellationToken)
                .GetAsyncEnumerator(cancellationToken);

            while (true)
            {
                bool hasNext;
                VKResult<VKChatStreamingResponse> item;
                try
                {
                    hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
                    item = hasNext ? enumerator.Current : default!;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    streamFailureErrors = [VKError.Failure("AI.Psyche.Pipeline.StreamingFailed", ex.Message)];
                    break;
                }

                if (!hasNext)
                {
                    break;
                }

                if (item.IsFailure)
                {
                    streamFailureErrors = item.Errors;
                    break;
                }

                var chunk = item.Value;
                if (!string.IsNullOrEmpty(chunk.ModelId))
                {
                    lastModelId = chunk.ModelId;
                }

                if (chunk.Metadata is not null)
                {
                    lastMetadata = chunk.Metadata;
                }

                if (!string.IsNullOrEmpty(chunk.Delta))
                {
                    contentBuilder.Append(chunk.Delta);
                }

                if (chunk.IsFinal)
                {
                    lastUsage = chunk.Usage ?? lastUsage;
                    if (!string.IsNullOrEmpty(chunk.Delta) || !string.IsNullOrEmpty(chunk.ReasoningDelta))
                    {
                        yield return VKResult.Success(new VKPsycheStreamingChunk
                        {
                            Delta = chunk.Delta,
                            ReasoningDelta = chunk.ReasoningDelta,
                            Role = chunk.Role,
                            ModelId = lastModelId,
                            IsFinal = false,
                            Metadata = chunk.Metadata
                        });
                    }

                    continue;
                }

                yield return VKResult.Success(new VKPsycheStreamingChunk
                {
                    Delta = chunk.Delta,
                    ReasoningDelta = chunk.ReasoningDelta,
                    Role = chunk.Role,
                    ModelId = lastModelId,
                    IsFinal = false,
                    Metadata = chunk.Metadata
                });
            }
        }
        finally
        {
            var llmElapsedMs = _timeProvider.GetElapsedTime(llmStartTimestamp).TotalMilliseconds;
            context.ResponseBuilder.ProfilingMetrics[VKPsycheProfilingKeys.LLMInvocation] = llmElapsedMs;
            if (enumerator is not null)
            {
                try
                {
                    await enumerator.DisposeAsync().ConfigureAwait(false);
                }
                catch
                {
                    // Suppress disposal errors on stream abort.
                }
            }
        }

        var llmDurationMs = _timeProvider.GetElapsedTime(llmStartTimestamp).TotalMilliseconds;
        if (streamFailureErrors is not null)
        {
            PipelineDiagnostics.RecordLLMInvocation(llmDurationMs, modelId, false);
            var firstErr = streamFailureErrors[0];
            llmActivity?.SetStatus(ActivityStatusCode.Error, firstErr.Description);
            llmActivity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ErrorCode, firstErr.Code);

            var pipelineFailMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            PipelineDiagnostics.RecordPipelineExecution(pipelineFailMs, false);
            activity?.SetStatus(ActivityStatusCode.Error, firstErr.Description);
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ErrorCode, firstErr.Code);
            _logger.ExecutionFailed(context.CorrelationId, firstErr.Code, firstErr.Description);
            yield return VKResult.Failure<VKPsycheStreamingChunk>(streamFailureErrors);
            yield break;
        }

        PipelineDiagnostics.RecordLLMInvocation(llmDurationMs, modelId, true);
        llmActivity?.SetStatus(ActivityStatusCode.Ok);

        var chatResponse = new VKChatResponse
        {
            Message = new VKChatMessage
            {
                Role = VKChatRole.Assistant,
                Content = contentBuilder.ToString()
            },
            Usage = lastUsage,
            Metadata = lastMetadata
        };

        context.SetState(chatResponse);
        context.ResponseBuilder.ChatResponse = chatResponse;
        if (lastUsage is not null)
        {
            context.ResponseBuilder.Usage = lastUsage;
            llmActivity?.SetTag(VKPsycheDiagnosticsConstants.Tags.PromptTokens, lastUsage.InputTokens);
            llmActivity?.SetTag(VKPsycheDiagnosticsConstants.Tags.CompletionTokens, lastUsage.OutputTokens);
            llmActivity?.SetTag(VKPsycheDiagnosticsConstants.Tags.TotalTokens, lastUsage.TotalTokens);

            if (context.TokenBudget?.TotalLimit is { } totalLimit && totalLimit > 0)
            {
                double utilization = (double)lastUsage.TotalTokens / totalLimit;
                llmActivity?.SetTag(VKPsycheDiagnosticsConstants.Tags.BudgetUtilizationRatio, Math.Round(utilization, 4));
            }
        }

        var afterResult = await ExecuteAfterStagesAsync(context, cancellationToken).ConfigureAwait(false);
        var totalDurationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        if (afterResult.IsFailure)
        {
            PipelineDiagnostics.RecordPipelineExecution(totalDurationMs, false);
            activity?.SetStatus(ActivityStatusCode.Error, afterResult.FirstError.Description);
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ErrorCode, afterResult.FirstError.Code);
            _logger.ExecutionFailed(context.CorrelationId, afterResult.FirstError.Code, afterResult.FirstError.Description);
            yield return VKResult.Failure<VKPsycheStreamingChunk>(afterResult.Errors);
            yield break;
        }

        PipelineDiagnostics.RecordPipelineExecution(totalDurationMs, true);
        activity?.SetStatus(ActivityStatusCode.Ok);
        _logger.ExecutionCompleted(context.CorrelationId, totalDurationMs);

        yield return VKResult.Success(new VKPsycheStreamingChunk
        {
            Delta = string.Empty,
            Role = VKChatRole.Assistant,
            ModelId = lastModelId,
            IsFinal = true,
            Usage = lastUsage,
            Metadata = lastMetadata,
            FinalResponse = BuildResponse(context)
        });
    }

    private static void AttachBudgetTags(Activity? activity, VKPsycheContext context)
    {
        if (context.TokenBudget is not { } budget)
        {
            return;
        }

        if (budget.TotalLimit.HasValue)
        {
            activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.BudgetTotalLimit, budget.TotalLimit.Value);
        }

        activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.BudgetAvailablePrompt, budget.AvailablePromptBudget);
        activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.BudgetReservedResponse, budget.ReservedResponseTokens);
    }

    private static VKChatArgs? EnrichEstimatedTokens(VKPsycheContext context, VKChatArgs? chatArgs)
    {
        if (context.ResponseBuilder.TotalEstimatedTokens > 0 && chatArgs?.EstimatedContextTokens is null)
        {
            return (chatArgs ?? new VKChatArgs()) with
            {
                EstimatedContextTokens = context.ResponseBuilder.TotalEstimatedTokens
            };
        }

        return chatArgs;
    }

    protected override async Task<VKResult> InvokeTerminalAsync(
        VKPsycheContext context,
        CancellationToken cancellationToken)
    {
        if (context.Services.GetService<IVKChatEngine>() is not { } chatEngine)
        {
            return VKResult.Failure(VKPipelineErrors.ChatEngineNotFound);
        }

        var chatArgs = EnrichEstimatedTokens(context, context.Args<VKChatArgs>());
        var modelMetadata = context.State<VKAIModelMetadata>();
        var modelId = modelMetadata?.ModelId ?? "unknown";

        using var activity = PipelineDiagnostics.Source.StartActivity("psyche.llm.invoke");
        activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.RequestModel, modelId);

        var startTimestamp = _timeProvider.GetTimestamp();
        try
        {
            var chatResult = await chatEngine.SendAsync(context.ResponseBuilder.Messages, chatArgs, cancellationToken).ConfigureAwait(false);
            var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;

            PipelineDiagnostics.RecordLLMInvocation(elapsedMs, modelId, chatResult.IsSuccess);

            if (chatResult.IsFailure)
            {
                activity?.SetStatus(ActivityStatusCode.Error, chatResult.FirstError.Description);
                activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ErrorCode, chatResult.FirstError.Code);
                return VKResult.Failure(chatResult.Errors);
            }

            activity?.SetStatus(ActivityStatusCode.Ok);
            context.SetState(chatResult.Value);

            context.ResponseBuilder.ChatResponse = chatResult.Value;
            if (chatResult.Value.Usage is not null)
            {
                context.ResponseBuilder.Usage = chatResult.Value.Usage;
                activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.PromptTokens, chatResult.Value.Usage.InputTokens);
                activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.CompletionTokens, chatResult.Value.Usage.OutputTokens);
                activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.TotalTokens, chatResult.Value.Usage.TotalTokens);

                // Compute and attach budget utilization ratio if total limit is available
                if (context.TokenBudget?.TotalLimit is { } totalLimit && totalLimit > 0)
                {
                    double utilization = (double)chatResult.Value.Usage.TotalTokens / totalLimit;
                    activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.BudgetUtilizationRatio, Math.Round(utilization, 4));
                }
            }

            if (!string.IsNullOrWhiteSpace(chatResult.Value.FinishReason))
            {
                activity?.SetTag(VKPsycheDiagnosticsConstants.Tags.ResponseFinishReasons, new[] { chatResult.Value.FinishReason });
            }

            return VKResult.Success();
        }
        catch
        {
            PipelineDiagnostics.RecordLLMInvocation(_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds, modelId, false);
            throw;
        }
        finally
        {
            context.ResponseBuilder.ProfilingMetrics[VKPsycheProfilingKeys.LLMInvocation] =
                _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        }
    }

    protected override async Task<VKResult> ExecuteComponentAsync(
        IVKPipelineComponent<VKPsycheContext> component,
        VKPsycheContext context,
        CancellationToken cancellationToken)
    {
        // Zero-Reflection: Dispatch directly via IVKPsychePipelineStage polymorphic contract
        var (stageName, traceName) = component is IVKPsychePipelineStage psycheStage
            ? (psycheStage.StageName, psycheStage.TraceName)
            : (component.Name, $"psyche.stage.{component.Name.ToLowerInvariant()}");

        using var activity = PipelineDiagnostics.Source.StartActivity(traceName);
        activity?.SetPsycheStage(stageName);
        activity?.SetPsycheCorrelationId(context.CorrelationId);

        var startTimestamp = _timeProvider.GetTimestamp();
        bool isSuccess = false;
        try
        {
            var result = await component.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                activity?.SetGenAiError(result.FirstError.Code, result.FirstError.Description);
            }
            else
            {
                isSuccess = true;
                activity?.SetGenAiOk();
            }
            return result;
        }
        catch (System.Exception ex)
        {
            activity?.SetGenAiError("UNHANDLED_STAGE_EXCEPTION", ex.Message);
            throw;
        }
        finally
        {
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            var profilingKey = $"{stageName}Stage";
            context.ResponseBuilder.ProfilingMetrics[profilingKey] = durationMs;
            PipelineDiagnostics.RecordStageExecution(durationMs, stageName, isSuccess);
        }
    }

    protected override VKPsycheResponse BuildResponse(VKPsycheContext context)
    {
        VKGuard.NotNull(context);
        return context.ResponseBuilder.Build(context);
    }

    protected override bool CheckAborted(VKPsycheContext context) => context.IsAborted;

    protected override bool CheckCompleted(VKPsycheContext context) => context.IsCompleted;

    protected override VKResult GetAbortResult(VKPsycheContext context) => VKResult.Failure(VKPipelineErrors.Aborted);
}
