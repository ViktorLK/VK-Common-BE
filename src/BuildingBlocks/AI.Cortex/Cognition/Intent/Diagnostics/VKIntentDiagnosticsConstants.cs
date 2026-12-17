using System.Diagnostics.CodeAnalysis;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Public diagnostic tokens for the Cognition/Intent feature slice.
/// Follows BB.04.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Static constants registry without logic.")]
public static class VKIntentDiagnosticsConstants
{
    private const int IntentBase = VKCortexDiagnosticOffsets.Intent;

    public const int IntentExtractedEventId = IntentBase + 1;
    public const int IntentExtractionTimeoutEventId = IntentBase + 2;
    public const int StructuredOutputFallbackEventId = IntentBase + 3;
    public const int IntentExtractionFailedEventId = IntentBase + 4;
    public const int IntentStageSkippedPreResolvedEventId = IntentBase + 5;
    public const int IntentStageSkippedModeEventId = IntentBase + 6;
    public const int IntentStrategyEscalatedEventId = IntentBase + 7;
    public const int IntentFieldConfidenceFallbackEventId = IntentBase + 8;

    public static class Metrics
    {
        public const string ExtractionDuration = "vk.ai.cortex.intent.extraction_duration";
        public const string Extractions = "vk.ai.cortex.intent.extractions";
    }

    public static class Tags
    {
        public const string Source = "vk.ai.intent.source";
        public const string Target = "vk.ai.intent.target";
    }
}
