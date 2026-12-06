using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Psyche.Common.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche;

/// <summary>
/// AI.Psyche Block Marker.
/// Follows BB.02.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Marker type used for dependency resolution and metadata; contains no business logic.")]
[VKBlockMarker(Dependencies = [typeof(VKAIBlock)], Toggleable = false)]
public sealed partial class VKAIPsycheBlock
{
    static partial void RegisterBlockCustom(IVKAIPsycheBuilder builder)
    {
        // [BB.08] Pull up required AI Catalog and Prompting features idempotently.
        builder.Services.AddVKAIBlock(builder.Configuration).AddVKCatalog().AddVKPrompting();

        builder.Services.TryAddScoped<IVKPsycheModelFactory, DefaultPsycheModelFactory>();
        builder.Services.TryAddScoped<IVKPsycheTokenEvaluator, DefaultPsycheTokenEvaluator>();

        // [BB.06]
        builder.AddVKAIPsycheDefaultFeatures();
    }

    static partial void ValidateBlockCustom(VKAIPsycheOptions options, List<string> failures)
    {
        if (options.MaxContextBudget.HasValue && options.MaxContextBudget.Value <= 0)
        {
            failures.Add("MaxContextBudget, if set, must be greater than zero.");
        }

        if (options.ResponseReservedTokens < 0)
        {
            failures.Add("ResponseReservedTokens cannot be negative.");
        }
    }
}
