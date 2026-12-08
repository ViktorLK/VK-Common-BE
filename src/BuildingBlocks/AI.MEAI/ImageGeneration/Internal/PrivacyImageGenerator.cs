#pragma warning disable MEAI001

using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.ImageGeneration.Internal;

/// <summary>
/// Intercepts image generation prompts and masks PII fail-closed while preserving original images (MEA-03, MEA-04).
/// </summary>
internal sealed class PrivacyImageGenerator(
    IImageGenerator innerGenerator,
    IVKPrivacyFilter privacyFilter)
    : DelegatingImageGenerator(VKGuard.NotNull(innerGenerator))
{
    private readonly IVKPrivacyFilter _privacyFilter = VKGuard.NotNull(privacyFilter);

    public override async Task<ImageGenerationResponse> GenerateAsync(
        ImageGenerationRequest request,
        ImageGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);

        var effectiveRequest = request;
        if (!string.IsNullOrWhiteSpace(request.Prompt))
        {
            var maskRes = await _privacyFilter.MaskAsync(request.Prompt, cancellationToken).ConfigureAwait(false);
            if (maskRes.IsFailure || maskRes.Value is null)
            {
                var error = maskRes.IsFailure
                    ? maskRes.FirstError
                    : VKAIErrors.SafetyViolation("Privacy filter returned an empty result.");
                throw new AISecurityException(error, 1.0f);
            }

            if (maskRes.Value.MaskedText != request.Prompt)
            {
                effectiveRequest = new ImageGenerationRequest(maskRes.Value.MaskedText, request.OriginalImages);
            }
        }

        return await base.GenerateAsync(effectiveRequest, options, cancellationToken).ConfigureAwait(false);
    }
}
