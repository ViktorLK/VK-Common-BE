using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Centralized error definitions for EfferentGuardrails.
/// </summary>
public static class VKEfferentGuardrailsErrors
{
    public static VKError ContentViolation(string reason) => VKError.Validation(
        "AI.Efferent.Guardrails.Violation",
        $"Output policy violation: {reason}");

    public static VKError ProviderNotConfigured(string capability) => VKError.Failure(
        "AI.Efferent.Guardrails.ProviderNotConfigured",
        $"Guardrail capability '{capability}' is enabled in options, but no provider is registered.");
}
