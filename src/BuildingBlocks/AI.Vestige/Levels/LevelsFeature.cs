using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Vestige.Levels.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

[VKFeature(typeof(VKAIVestigeBlock), OptionsType = typeof(VKAILevelsOptions))]
internal sealed partial class LevelsFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAILevelsOptions options)
    {
        _ = options;
        services.TryAddSingleton<IVKAIAuditLevelResolver, DefaultAuditLevelResolver>();
    }

    static partial void ValidateFeatureCustom(VKAILevelsOptions options, List<string> failures)
    {
        if (!Enum.IsDefined(options.DefaultLevel))
        {
            failures.Add("DefaultLevel must be a defined VKAIAuditCaptureLevel value.");
        }

        if (!Enum.IsDefined(options.ErrorUpgradeLevel))
        {
            failures.Add("ErrorUpgradeLevel must be a defined VKAIAuditCaptureLevel value.");
        }

        if (options.MaxPayloadBytes <= 0)
        {
            failures.Add("MaxPayloadBytes must be greater than zero.");
        }
    }
}
