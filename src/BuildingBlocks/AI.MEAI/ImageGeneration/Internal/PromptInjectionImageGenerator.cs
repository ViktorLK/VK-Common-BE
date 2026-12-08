#pragma warning disable MEAI001

using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VK.Blocks.AI.MEAI.Common.Diagnostics.Internal;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.ImageGeneration.Internal;

/// <summary>
/// Intercepts image generation requests and detects prompt injection attacks fail-closed (MEA-03, MEA-04).
/// </summary>
internal sealed class PromptInjectionImageGenerator(
    IImageGenerator innerGenerator,
    IVKInjectionDetector detector,
    ILogger? logger = null)
    : DelegatingImageGenerator(VKGuard.NotNull(innerGenerator))
{
    private readonly IVKInjectionDetector _detector = VKGuard.NotNull(detector);
    private readonly ILogger _logger = logger ?? NullLogger.Instance;

    public override async Task<ImageGenerationResponse> GenerateAsync(
        ImageGenerationRequest request,
        ImageGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);

        if (!string.IsNullOrWhiteSpace(request.Prompt))
        {
            var detectRes = await _detector.DetectAsync(request.Prompt, cancellationToken).ConfigureAwait(false);
            if (detectRes.IsFailure || detectRes.Value is null)
            {
                var error = detectRes.IsFailure
                    ? detectRes.FirstError
                    : VKAIErrors.SafetyViolation("Prompt injection detector returned an empty result.");
                throw new AISecurityException(error, 1.0f);
            }

            if (detectRes.Value.IsInjectionDetected)
            {
                var patternType = detectRes.Value.DetectedPatternType ?? "PromptInjection";
                var confidence = detectRes.Value.ConfidenceScore;
                _logger.PromptInjectionDetected(patternType, confidence, Activity.Current?.TraceId.ToString());
                throw new AISecurityException(VKAIErrors.PromptInjectionDetected, confidence);
            }
        }

        return await base.GenerateAsync(request, options, cancellationToken).ConfigureAwait(false);
    }
}
