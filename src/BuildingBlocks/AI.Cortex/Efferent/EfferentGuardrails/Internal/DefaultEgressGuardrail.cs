using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.EfferentGuardrails.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentGuardrails.Internal;

internal sealed class DefaultEgressGuardrail : IVKEgressGuardrail
{
    private readonly IVKPrivacyFilter? _privacyFilter;
    private readonly IVKModerationEngine? _moderationEngine;
    private readonly VKEfferentGuardrailsOptions _options;
    private readonly ILogger<DefaultEgressGuardrail> _logger;

    // [CS.07] Optional dependencies from toggleable AI Guardrails features
    public DefaultEgressGuardrail(
        VKEfferentGuardrailsOptions options,
        ILogger<DefaultEgressGuardrail> logger,
        IVKPrivacyFilter? privacyFilter = null,
        IVKModerationEngine? moderationEngine = null)
    {
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
        _privacyFilter = privacyFilter;
        _moderationEngine = moderationEngine;
    }

    public async Task<VKResult<string>> ValidateOutputSafetyAsync(string text, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(text);

        var processedText = text;

        if (_options.EnableContentModeration)
        {
            if (_moderationEngine is null)
            {
                var error = VKEfferentGuardrailsErrors.ProviderNotConfigured("ContentModeration");
                EfferentGuardrailsDiagnostics.ContentModerationCheckFailed(_logger, error.Code);
                if (_options.BlockOnViolation)
                {
                    return VKResult.Failure<string>(error);
                }
            }
            else
            {
                var modResult = await _moderationEngine.CheckContentAsync(processedText, cancellationToken).ConfigureAwait(false);
                if (modResult.IsFailure)
                {
                    EfferentGuardrailsDiagnostics.ContentModerationCheckFailed(_logger, modResult.FirstError.Code);
                    if (_options.BlockOnViolation)
                    {
                        return VKResult.Failure<string>(modResult.FirstError);
                    }
                }
                else if (modResult.Value.IsFlagged)
                {
                    string reason = modResult.Value.FlaggedReason ?? "Unspecified";
                    EfferentGuardrailsDiagnostics.ContentViolationDetected(_logger, reason);
                    if (_options.BlockOnViolation)
                    {
                        return VKResult.Failure<string>(VKEfferentGuardrailsErrors.ContentViolation(reason));
                    }
                }
            }
        }

        if (_options.EnableDataLeakPrevention)
        {
            if (_privacyFilter is null)
            {
                var error = VKEfferentGuardrailsErrors.ProviderNotConfigured("DataLeakPrevention");
                EfferentGuardrailsDiagnostics.PrivacyFilteringFailed(_logger, error.Code);
                if (_options.BlockOnViolation)
                {
                    return VKResult.Failure<string>(error);
                }
            }
            else
            {
                var piiResult = await _privacyFilter.MaskAsync(processedText, cancellationToken).ConfigureAwait(false);
                if (piiResult.IsFailure)
                {
                    EfferentGuardrailsDiagnostics.PrivacyFilteringFailed(_logger, piiResult.FirstError.Code);
                    if (_options.BlockOnViolation)
                    {
                        return VKResult.Failure<string>(piiResult.FirstError);
                    }
                }
                else
                {
                    processedText = piiResult.Value.MaskedText;
                }
            }
        }

        return VKResult.Success(processedText);
    }
}
