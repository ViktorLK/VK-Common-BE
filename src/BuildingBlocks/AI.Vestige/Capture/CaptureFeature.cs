using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Vestige.Capture.Internal;
using VK.Blocks.AI.Vestige.Redaction.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

[VKFeature(typeof(VKAIVestigeBlock), OptionsType = typeof(VKAICaptureOptions))]
internal sealed partial class CaptureFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAICaptureOptions options)
    {
        _ = options;
        services.TryAddSingleton<InMemoryAuditStore>();
        services.TryAddSingleton<IVKAIAuditWriter>(sp => sp.GetRequiredService<InMemoryAuditStore>());
        services.TryAddSingleton<VestigeAuditChannel>();
        services.TryAddSingleton<VestigeRuntimeHealthState>();
        services.TryAddSingleton<VestigeAuditSink>();
        services.TryAddSingleton(sp => new VKAIVestigeHealthCheck(
            sp.GetRequiredService<VestigeRuntimeHealthState>(),
            sp.GetRequiredService<VKAICaptureOptions>()));
        services.AddHostedService<VestigeRedactionStartupValidator>();
        services.AddHostedService<VestigeBatchFlushWorker>();
        services.AddHealthChecks().AddCheck<VKAIVestigeHealthCheck>("vk_ai_vestige");
    }

    static partial void ValidateFeatureCustom(VKAICaptureOptions options, List<string> failures)
    {
        if (options.QueueCapacity <= 0)
        {
            failures.Add("QueueCapacity must be greater than zero.");
        }

        if (options.BatchSize <= 0)
        {
            failures.Add("BatchSize must be greater than zero.");
        }

        if (options.FlushIntervalMs <= 0)
        {
            failures.Add("FlushIntervalMs must be greater than zero.");
        }

        if (options.InMemoryMaxRecords <= 0)
        {
            failures.Add("InMemoryMaxRecords must be greater than zero.");
        }

        if (options.DegradedQueueUtilizationThreshold <= 0.0 || options.DegradedQueueUtilizationThreshold > 1.0)
        {
            failures.Add("DegradedQueueUtilizationThreshold must be within (0.0, 1.0].");
        }

        if (options.DegradedConsecutiveFailuresThreshold <= 0)
        {
            failures.Add("DegradedConsecutiveFailuresThreshold must be greater than zero.");
        }
    }
}
