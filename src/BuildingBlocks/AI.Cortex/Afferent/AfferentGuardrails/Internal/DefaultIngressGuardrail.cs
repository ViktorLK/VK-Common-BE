using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.AfferentGuardrails.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentGuardrails.Internal;

internal sealed class DefaultIngressGuardrail : IVKIngressGuardrail
{
    private readonly IVKPrivacyFilter? _privacyFilter;
    private readonly IVKInjectionDetector? _injectionDetector;
    private readonly IVKModerationEngine? _moderationEngine;
    private readonly VKAfferentGuardrailsOptions _options;
    private readonly ILogger<DefaultIngressGuardrail> _logger;

    // [CS.07] Optional dependencies from toggleable AI Guardrails features
    public DefaultIngressGuardrail(
        VKAfferentGuardrailsOptions options,
        ILogger<DefaultIngressGuardrail> logger,
        IVKPrivacyFilter? privacyFilter = null,
        IVKInjectionDetector? injectionDetector = null,
        IVKModerationEngine? moderationEngine = null)
    {
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
        _privacyFilter = privacyFilter;
        _injectionDetector = injectionDetector;
        _moderationEngine = moderationEngine;
    }

    public async Task<VKResult<string>> ValidateSafetyAsync(string text, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(text);

        var processedText = text;

        // 1. Content Moderation
        if (_options.EnableContentModeration)
        {
            if (_moderationEngine is null)
            {
                var error = VKAfferentGuardrailsErrors.ProviderNotConfigured("ContentModeration");
                AfferentGuardrailsDiagnostics.ContentModerationCheckFailed(_logger, error.Code);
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
                    AfferentGuardrailsDiagnostics.ContentModerationCheckFailed(_logger, modResult.FirstError.Code);
                    if (_options.BlockOnViolation)
                    {
                        return VKResult.Failure<string>(modResult.FirstError);
                    }
                }
                else if (modResult.Value.IsFlagged)
                {
                    string reason = modResult.Value.FlaggedReason ?? "Unspecified";
                    AfferentGuardrailsDiagnostics.GuardrailsViolationDetected(_logger, "ContentModeration", reason);
                    if (_options.BlockOnViolation)
                    {
                        return VKResult.Failure<string>(VKAfferentGuardrailsErrors.ContentViolation(reason));
                    }
                }
            }
        }

        // 2. Prompt Injection Detection
        if (_options.EnableInjectionDetection)
        {
            if (_injectionDetector is null)
            {
                var error = VKAfferentGuardrailsErrors.ProviderNotConfigured("InjectionDetection");
                AfferentGuardrailsDiagnostics.InjectionDetectionFailed(_logger, error.Code);
                if (_options.BlockOnViolation)
                {
                    return VKResult.Failure<string>(error);
                }
            }
            else
            {
                var injectResult = await _injectionDetector.DetectAsync(processedText, cancellationToken).ConfigureAwait(false);
                if (injectResult.IsFailure)
                {
                    AfferentGuardrailsDiagnostics.InjectionDetectionFailed(_logger, injectResult.FirstError.Code);
                    if (_options.BlockOnViolation)
                    {
                        return VKResult.Failure<string>(injectResult.FirstError);
                    }
                }
                else if (injectResult.Value.IsInjectionDetected)
                {
                    AfferentGuardrailsDiagnostics.GuardrailsViolationDetected(_logger, "PromptInjection", $"ConfidenceScore={injectResult.Value.ConfidenceScore:F2}");
                    if (_options.BlockOnViolation)
                    {
                        return VKResult.Failure<string>(VKAfferentGuardrailsErrors.PromptInjectionDetected);
                    }
                }
            }
        }

        // 3. Privacy Filtering (PII Masking)
        if (_options.EnablePrivacyFiltering)
        {
            if (_privacyFilter is null)
            {
                var error = VKAfferentGuardrailsErrors.ProviderNotConfigured("PrivacyFiltering");
                AfferentGuardrailsDiagnostics.PrivacyFilteringFailed(_logger, error.Code);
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
                    AfferentGuardrailsDiagnostics.PrivacyFilteringFailed(_logger, piiResult.FirstError.Code);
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
