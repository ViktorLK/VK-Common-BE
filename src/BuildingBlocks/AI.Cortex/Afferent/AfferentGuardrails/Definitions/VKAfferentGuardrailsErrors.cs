using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Centralized error definitions for AfferentGuardrails.
/// </summary>
public static class VKAfferentGuardrailsErrors
{
    public static readonly VKError PromptInjectionDetected = VKError.Forbidden(
        "AI.Afferent.Guardrails.Injection",
        "Prompt injection attack detected.");

    public static VKError ContentViolation(string reason) => VKError.Validation(
        "AI.Afferent.Guardrails.Violation",
        $"Content policy violation: {reason}");

    public static VKError ProviderNotConfigured(string capability) => VKError.Failure(
        "AI.Afferent.Guardrails.ProviderNotConfigured",
        $"Guardrail capability '{capability}' is enabled in options, but no provider is registered.");
}
