using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.Vestige.Retention.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

[VKFeature(typeof(VKAIVestigeBlock), OptionsType = typeof(VKAIRetentionOptions))]
internal sealed partial class RetentionFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAIRetentionOptions options)
    {
        if (options.Enabled)
        {
            services.AddHostedService<VestigeRetentionCleanupWorker>();
        }
    }

    static partial void ValidateFeatureCustom(VKAIRetentionOptions options, List<string> failures)
    {
        if (options.MetadataTtlDays <= 0)
        {
            failures.Add("MetadataTtlDays must be greater than zero.");
        }

        if (options.PayloadTtlDays <= 0)
        {
            failures.Add("PayloadTtlDays must be greater than zero.");
        }

        if (options.PayloadTtlDays > options.MetadataTtlDays)
        {
            failures.Add("PayloadTtlDays must be less than or equal to MetadataTtlDays.");
        }

        if (options.CleanupIntervalMinutes <= 0)
        {
            failures.Add("CleanupIntervalMinutes must be greater than zero.");
        }

        if (options.CleanupBatchSize <= 0)
        {
            failures.Add("CleanupBatchSize must be greater than zero.");
        }

        if (options.MaxBatchesPerRun <= 0)
        {
            failures.Add("MaxBatchesPerRun must be greater than zero.");
        }
    }
}
