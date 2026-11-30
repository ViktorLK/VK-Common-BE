using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Eidos.Schema.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

[VKFeature(typeof(VKAIEidosBlock), OptionsType = typeof(VKSchemaOptions))]
internal sealed partial class SchemaFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKSchemaOptions options)
    {
        services.TryAddSingleton<IVKSchemaResolver, DefaultSchemaResolver>();
        services.TryAddSingleton<IVKSchemaMigrator, DefaultSchemaMigrator>();
        services.TryAddSingleton<IVKSchemaEvolutionAnalyzer, DefaultSchemaEvolutionAnalyzer>();
    }

    static partial void ValidateFeatureCustom(VKSchemaOptions options, System.Collections.Generic.List<string> failures)
    {
        if (options.MaxCachedSchemas < 1)
        {
            failures.Add("MaxCachedSchemas must be at least 1.");
        }

        if (options.MaxRegisteredContracts < 1)
        {
            failures.Add("MaxRegisteredContracts must be at least 1.");
        }
    }
}
