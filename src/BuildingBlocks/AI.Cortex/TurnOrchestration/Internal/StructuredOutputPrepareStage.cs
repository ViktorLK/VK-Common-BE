using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Common.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.TurnOrchestration.Internal;

/// <summary>
/// Thin Psyche Before-phase bridge preparing <see cref="VKStructuredOutputRequest"/> via <see cref="IVKStructuredOutputProcessor"/>
/// without introducing any dependency from <c>AI.Cortex</c> or <c>AI.Psyche</c> onto <c>AI.Eidos</c> ([ARCH-02], [CTX-01]).
/// </summary>
internal sealed class StructuredOutputPrepareStage(
    IVKStructuredOutputProcessor structuredOutputProcessor,
    VKTurnOrchestrationOptions options,
    ILogger<StructuredOutputPrepareStage> logger) : IVKPsychePipelineStage
{
    private readonly IVKStructuredOutputProcessor _structuredOutputProcessor = VKGuard.NotNull(structuredOutputProcessor);
    private readonly VKTurnOrchestrationOptions _options = VKGuard.NotNull(options);
    private readonly ILogger<StructuredOutputPrepareStage> _logger = VKGuard.NotNull(logger);

    public bool IsActive => true;

    public VKPipelineSchedule Schedule => VKCortexPipelineScheduler.Before.StructuredOutputPrepare;

    public string TraceName => "psyche.stage.structured_output_prepare";

    public string StageName => "StructuredOutputPrepare";

    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var request = context.Args<VKStructuredOutputRequest>();
        if (request is null)
        {
            return VKResult.Success();
        }

        var sessionId = context.Request.SessionId.ToString();
        if (!_options.EnableStructuredOutput)
        {
            _logger.StructuredOutputFailed(sessionId, VKAIErrors.StructuredOutputDisabled.Code);
            return VKResult.Failure(VKAIErrors.StructuredOutputDisabled);
        }

        var originalChatArgs = context.Args<VKChatArgs>() ?? new VKChatArgs();
        var originalProvider = originalChatArgs.Provider;
        var chatArgs = originalChatArgs;
        if (chatArgs.ModelId is null || chatArgs.Provider is null)
        {
            var metadata = context.State<VKAIModelMetadata>();
            if (metadata is not null)
            {
                chatArgs = chatArgs with
                {
                    ModelId = chatArgs.ModelId ?? metadata.ModelId,
                    Provider = chatArgs.Provider ?? metadata.Provider
                };
            }
        }

        var prepResult = await _structuredOutputProcessor.PrepareAsync(request, chatArgs, cancellationToken).ConfigureAwait(false);
        if (prepResult.IsFailure)
        {
            _logger.StructuredOutputFailed(sessionId, prepResult.FirstError.Code);
            return VKResult.Failure(prepResult.Errors);
        }

        var prep = prepResult.Value;
        var projectedChatArgs = originalProvider is null && prep.ProjectedChatArgs.Provider.HasValue
            ? prep.ProjectedChatArgs with { Provider = null }
            : prep.ProjectedChatArgs;
        context.SetState(prep);
        context.SetArgs(projectedChatArgs);

        if (!string.IsNullOrWhiteSpace(prep.HeaderPromptInstruction))
        {
            context.AddSegment(new VKPromptSegment
            {
                Coordinates = new VKPromptCoordinates
                {
                    RelativeDepth = VKPromptRelativeDepth.AfterDirective,
                    DepthPriority = 950
                },
                Payload = new VKPromptPayload
                {
                    Content = prep.HeaderPromptInstruction
                }
            });
        }

        if (!string.IsNullOrWhiteSpace(prep.TailPromptInstruction))
        {
            context.AddSegment(new VKPromptSegment
            {
                Coordinates = new VKPromptCoordinates
                {
                    TimelineDepth = 0,
                    DepthPriority = 950
                },
                Payload = new VKPromptPayload
                {
                    Content = prep.TailPromptInstruction
                }
            });
        }

        var targetName = request.TargetType?.Name ?? request.ContractName ?? "Unknown";
        _logger.StructuredOutputPrepared(sessionId, targetName);
        return VKResult.Success();
    }
}
