using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Common.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.TurnOrchestration.Internal;

/// <summary>
/// Thin single-pass Psyche Onion middleware completing structured output materialization via
/// <see cref="IVKStructuredOutputProcessor"/> immediately after the inner LLM call ([CTX-01], [CTX-02]).
/// </summary>
internal sealed class StructuredOutputMaterializeMiddleware(
    IVKStructuredOutputProcessor structuredOutputProcessor,
    ILogger<StructuredOutputMaterializeMiddleware> logger) : IVKPsycheMiddleware
{
    private readonly IVKStructuredOutputProcessor _structuredOutputProcessor = VKGuard.NotNull(structuredOutputProcessor);
    private readonly ILogger<StructuredOutputMaterializeMiddleware> _logger = VKGuard.NotNull(logger);

    public int MiddlewareOrder => VKCortexPipelineScheduler.Middleware.StructuredOutputMaterialize;

    public async Task<VKResult> InvokeAsync(
        VKPsycheContext context,
        VKPipelineDelegate next,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);
        VKGuard.NotNull(next);

        // Single-pass execution only; turn-level retries are strictly prohibited (CTX-02).
        var nextResult = await next().ConfigureAwait(false);
        if (nextResult.IsFailure)
        {
            return nextResult;
        }

        if (context.IsWeaveOnly)
        {
            return VKResult.Success();
        }

        var prep = context.State<VKStructuredOutputPreparation>();
        if (prep is null)
        {
            return VKResult.Success();
        }

        var sessionId = context.Request.SessionId.ToString();
        var rawContent = context.ResponseBuilder.ChatResponse?.Message?.Content ?? string.Empty;
        var matResult = _structuredOutputProcessor.Complete(rawContent, prep);
        if (matResult.IsFailure)
        {
            _logger.StructuredOutputFailed(sessionId, matResult.FirstError.Code);
            return VKResult.Failure(matResult.Errors);
        }

        var completed = matResult.Value;
        context.ResponseBuilder.Metadata[VKAIConstants.StructuredModelMetadataKey] = completed.Envelope;

        if (!string.IsNullOrEmpty(completed.NaturalLanguageContent) &&
            context.ResponseBuilder.ChatResponse?.Message is { } assistantMessage)
        {
            context.ResponseBuilder.ChatResponse = context.ResponseBuilder.ChatResponse with
            {
                Message = assistantMessage with { Content = completed.NaturalLanguageContent }
            };
        }

        var targetName = prep.TargetType?.Name ?? "StructuredModel";
        _logger.StructuredOutputMaterialized(sessionId, targetName);
        return VKResult.Success();
    }
}
