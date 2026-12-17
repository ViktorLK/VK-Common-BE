namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Semantic diagnostic constants for <c>VK.Blocks.AI.Vestige</c> ([BB.04], [OR.01]).
/// </summary>
public static class VKAIVestigeDiagnosticsConstants
{
    public static class Metrics
    {
        public const string EnqueuedTotal = "vk.ai.vestige.enqueued.total";
        public const string DroppedTotal = "vk.ai.vestige.dropped.total";
        public const string WrittenTotal = "vk.ai.vestige.written.total";
        public const string WriteFailuresTotal = "vk.ai.vestige.write.failures.total";
        public const string QueueDepth = "vk.ai.vestige.queue.depth";
        public const string QueueUtilization = "vk.ai.vestige.queue.utilization";
        public const string BatchSize = "vk.ai.vestige.batch.size";
        public const string BatchWriteDuration = "vk.ai.vestige.batch.write.duration";
        public const string RedactionFailuresTotal = "vk.ai.vestige.redaction.failures.total";
        public const string RetentionDeletedTotal = "vk.ai.vestige.retention.deleted.total";
    }

    public static class Tags
    {
        public const string Origin = "vk.ai.vestige.origin";
        public const string RecordKind = "vk.ai.vestige.record_kind";
        public const string CaptureLevel = "vk.ai.vestige.capture_level";
        public const string DropPolicy = "vk.ai.vestige.drop_policy";
        public const string ErrorCode = "vk.ai.vestige.error_code";
        public const string RetentionTarget = "vk.ai.vestige.retention_target";
    }
}
