using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Levels.Internal;

internal sealed class DefaultAuditLevelResolver(VKAILevelsOptions options) : IVKAIAuditLevelResolver
{
    private readonly VKAILevelsOptions _options = VKGuard.NotNull(options);

    public bool ShouldSkip(VKAIAuditRecord record)
    {
        VKGuard.NotNull(record);

        if (!_options.Enabled)
        {
            return true;
        }

        return _options.IgnoreEvaluationOrigin && record.Origin == VKAIAuditOrigin.Evaluation;
    }

    public VKAIAuditCaptureLevel ResolveLevel(VKAIAuditRecord record)
    {
        VKGuard.NotNull(record);

        var level = _options.TenantOverrides.TryGetValue(record.TenantId, out var tenantLevel)
            ? tenantLevel
            : _options.DefaultLevel;

        bool isError = record.Outcome != VKAIAuditOutcome.Succeeded
            || record.StructuredParseStatus == VKStructuredParseStatus.Failed;

        if (_options.UpgradeOnError && isError && _options.ErrorUpgradeLevel > level)
        {
            level = _options.ErrorUpgradeLevel;
        }

        return level;
    }
}
