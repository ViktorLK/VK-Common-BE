using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentText.Internal;

internal sealed class EfferentTextPipelineStage : IVKPsychePipelineStage
{
    private readonly IVKEfferentTextFormatter _outputFormatter;
    private readonly IVKEgressPacer _pacer;
    private readonly VKEfferentTextOptions _options;
    private readonly ILogger<EfferentTextPipelineStage> _logger;

    public bool IsActive => _options.Enabled;

    public VKPipelineSchedule Schedule => new(200, false, null, VKPipelinePhase.After); // Executes after EfferentGuardrails (100)

    public EfferentTextPipelineStage(
        IVKEfferentTextFormatter outputFormatter,
        IVKEgressPacer pacer,
        VKEfferentTextOptions options,
        ILogger<EfferentTextPipelineStage> logger)
    {
        _outputFormatter = VKGuard.NotNull(outputFormatter);
        _pacer = VKGuard.NotNull(pacer);
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
    }

    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        var rawContent = context.ResponseBuilder.ChatResponse?.Message.Content;
        if (string.IsNullOrWhiteSpace(rawContent))
        {
            return VKResult.Success();
        }

        var formatResult = await _outputFormatter.FormatOutputAsync(rawContent, cancellationToken).ConfigureAwait(false);
        if (formatResult.IsFailure)
        {
            return VKResult.Failure(formatResult.FirstError);
        }

        var formattedText = formatResult.Value;
        if (formattedText != rawContent && context.ResponseBuilder.ChatResponse?.Message is not null)
        {
            var originalMsg = context.ResponseBuilder.ChatResponse.Message;
            var updatedMsg = originalMsg with { Content = formattedText };
            context.ResponseBuilder.ChatResponse = context.ResponseBuilder.ChatResponse with { Message = updatedMsg };
        }

        if (_options.EnablePacing)
        {
            var pacingResult = _pacer.CalculatePacing([formattedText], _options);
            if (pacingResult.IsSuccess)
            {
                context.ResponseBuilder.Metadata["VKEgressPacingChunks"] = pacingResult.Value;
            }
        }

        return VKResult.Success();
    }
}
