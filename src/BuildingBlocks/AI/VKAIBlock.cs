using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Audit.Internal;
using VK.Blocks.AI.Decisions.Internal;
using VK.Blocks.AI.Guardrails.Privacy.Internal;
using VK.Blocks.AI.StructuredOutput.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

// [SG Marker] - This attribute triggers the Source Generator to generate module metadata and base implementation.
[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKAIBlock
{
    // [SG Hook]
    static partial void RegisterBlockCustom(IVKAIBuilder builder)
    {
        builder.Services.TryAddSingleton<IVKStructuredOutputProcessor, NoOpStructuredOutputProcessor>();
        builder.Services.TryAddSingleton<IVKAIAuditSink, NoOpAIAuditSink>();
        builder.Services.TryAddSingleton<IVKDecisionEngine, NoOpDecisionEngine>();
        builder.Services.TryAddSingleton<IVKPrivacyFilter, NoOpPrivacyFilter>();
    }

    // [SG Hook]
    static partial void ValidateBlockCustom(VKAIOptions options, List<string> failures)
    {
        _ = options;
        _ = failures;
    }
}
