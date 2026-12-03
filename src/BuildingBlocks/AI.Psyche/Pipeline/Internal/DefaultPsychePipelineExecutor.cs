using System;
using System.Collections.Generic;
using System.Diagnostics;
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

    protected override async Task<VKResult> InvokeTerminalAsync(
        VKPsycheContext context,
        CancellationToken cancellationToken)
    {
        if (context.Services.GetService<IVKChatEngine>() is not { } chatEngine)
        {
            return VKResult.Failure(VKPipelineErrors.ChatEngineNotFound);
        }

        var chatArgs = context.Args<VKChatArgs>();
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
