using System;
using System.Diagnostics.CodeAnalysis;
using VK.Blocks.Core.Diagnostics;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Public diagnostic tokens for the Situational Presence feature.
/// Follows BB.04 and OR.01.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Static diagnostics and telemetry constants.")]
public static class VKSituationDiagnosticsConstants
{
    // Logs (Event IDs)
    public static class Logs
    {
        public const int SituationResolved = VKCortexDiagnosticOffsets.Situation + 1;
        public const int SituationRendered = VKCortexDiagnosticOffsets.Situation + 2;
        public const int SituationCaptureFailed = VKCortexDiagnosticOffsets.Situation + 3;
    }

    public static class Metrics
    {
        public const string SituationsResolvedCount = "vk.ai.afferent.situation.resolved_count";
        public const string IdleDurationSeconds = "vk.ai.afferent.situation.idle_seconds";
    }

    public static class Tags
    {
        public const string StageName = "ai.afferent.stage";
        public const string SituationId = "ai.afferent.situation.id";
        public const string Channel = "vk.ai.situation.channel";
        public const string IsBusinessHours = "vk.ai.situation.is_business_hours";
    }
}
