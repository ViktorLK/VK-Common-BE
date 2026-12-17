using System.Diagnostics.CodeAnalysis;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Public diagnostic tokens for the Cognition/Attention feature slice.
/// Follows BB.04.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Static constants registry without logic.")]
public static class VKAttentionDiagnosticsConstants
{
    private const int AttentionBase = VKCortexDiagnosticOffsets.Attention;

    public const int AttentionFocusedSuccessEventId = AttentionBase + 1;
    public const int AttentionFilteringFailedEventId = AttentionBase + 2;
    public const int AttentionStageSkippedEventId = AttentionBase + 3;

    public static class Metrics
    {
        public const string CandidatesEvaluated = "vk.ai.cortex.attention.candidates_evaluated";
        public const string ItemsAdmitted = "vk.ai.cortex.attention.items_admitted";
        public const string FilterDuration = "vk.ai.cortex.attention.filter_duration";
    }

    public static class Tags
    {
        public const string TopCandidateSource = "vk.ai.attention.top_source";
        public const string FocusCount = "vk.ai.attention.focus_count";
    }
}
