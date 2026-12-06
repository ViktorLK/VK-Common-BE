using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Eidos.Materialization.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

[VKFeature(typeof(VKAIEidosBlock), OptionsType = typeof(VKMaterializationOptions))]
internal sealed partial class MaterializationFeature // [AP.01]
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKMaterializationOptions options)
    {
        services.TryAddSingleton<IVKMaterializationValidator, DefaultMaterializationValidator>();
        services.TryAddSingleton<IVKMaterializationBinder, DefaultMaterializationBinder>();
    }

    static partial void ValidateFeatureCustom(VKMaterializationOptions options, System.Collections.Generic.List<string> failures)
    {
        if (!Enum.IsDefined(options.ToleranceMode))
        {
            failures.Add("ToleranceMode must be a defined VKMaterializationToleranceMode value.");
        }
    }
}
