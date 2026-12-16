using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain and operational errors for the Cognition/Intent feature slice.
/// Follows CS.01.
/// </summary>
public static class VKIntentErrors
{
    public static readonly VKError InputRequired =
        VKError.Validation("Cortex.Intent.InputRequired", "User input cannot be null or whitespace.");

    public static readonly VKError RoutingFailed =
        VKError.Failure("Cortex.Intent.RoutingFailed", "Failed to route user input to an intent classification.");

    public static readonly VKError Timeout =
        VKError.Failure("Cortex.Intent.Timeout", "Intent triage exceeded the configured SLA timeout.");

    public static readonly VKError ArbitrationFailed =
        VKError.Failure("Cortex.Intent.ArbitrationFailed", "Failed to arbitrate intent candidates.");

    public static readonly VKError DecisionsStrategyNotConfigured =
        VKError.Validation(
            "Cortex.Intent.DecisionsStrategyNotConfigured",
            "Intent strategy 'Decisions' is requested without a configured decision engine or explicit EscalateTo strategy.");
}
