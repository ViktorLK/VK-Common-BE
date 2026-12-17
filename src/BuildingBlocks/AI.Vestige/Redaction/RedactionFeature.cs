using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Vestige.Redaction.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

[VKFeature(typeof(VKAIVestigeBlock), OptionsType = typeof(VKAIRedactionOptions))]
internal sealed partial class RedactionFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKAIRedactionOptions options)
    {
        if (options.Enabled)
        {
            services.TryAddSingleton<IVKAIAuditRedactor, RegexAuditRedactor>();
        }
    }

    static partial void ValidateFeatureCustom(VKAIRedactionOptions options, List<string> failures)
    {
        if (options.RegexTimeoutMs <= 0 || options.RegexTimeoutMs > 5000)
        {
            failures.Add("RegexTimeoutMs must be between 1 and 5000 milliseconds.");
        }

        foreach (var pattern in options.Patterns)
        {
            if (string.IsNullOrWhiteSpace(pattern))
            {
                continue;
            }

            try
            {
                _ = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
            }
            catch (ArgumentException ex)
            {
                failures.Add($"Invalid redaction regex pattern '{pattern}': {ex.Message}");
            }
        }
    }
}
