using System.Diagnostics.CodeAnalysis;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Public diagnostic tokens for the Cognition/Appraisal feature slice.
/// Follows BB.04.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Static constants registry without logic.")]
public static class VKAppraisalDiagnosticsConstants
{
    private const int AppraisalBase = VKCortexDiagnosticOffsets.Appraisal;

    public const int AppraisalCompletedEventId = AppraisalBase + 1;
    public const int AppraisalTimeoutEventId = AppraisalBase + 2;
    public const int AppraisalFailedEventId = AppraisalBase + 3;
    public const int AppraisalStageSkippedEventId = AppraisalBase + 4;

    public static class Metrics
    {
        public const string AppraisalDuration = "vk.ai.cortex.appraisal.duration";
        public const string RisksIdentified = "vk.ai.cortex.appraisal.risks_identified";
    }

    public static class Tags
    {
        public const string Source = "vk.ai.appraisal.source";
        public const string HasUnstatedIntent = "vk.ai.appraisal.has_unstated_intent";
    }
}
