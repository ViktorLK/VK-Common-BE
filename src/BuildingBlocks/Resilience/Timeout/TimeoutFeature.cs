using System;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

[VKFeature(typeof(VKResilienceBlock), OptionsType = typeof(VKTimeoutOptions))]
internal sealed partial class TimeoutFeature
{
    static partial void ValidateFeatureCustom(VKTimeoutOptions options, System.Collections.Generic.List<string> failures)
    {
        if (options.Duration <= TimeSpan.Zero)
        {
            failures.Add("Duration must be greater than zero.");
        }

        if (options.TotalTimeout is { } totalTimeout && totalTimeout <= TimeSpan.Zero)
        {
            failures.Add("TotalTimeout must be greater than zero when specified.");
        }

        if (options.AttemptTimeout is { } attemptTimeout && attemptTimeout <= TimeSpan.Zero)
        {
            failures.Add("AttemptTimeout must be greater than zero when specified.");
        }
    }
}
