using Polly;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience.Common.Internal;

/// <summary>
/// Contributes pre-compiled Polly resilience strategies directly into a unified <see cref="ResiliencePipelineBuilder{TResult}"/>.
/// </summary>
internal interface IPollyStrategyContributor
{
    void Configure(ResiliencePipelineBuilder<VKResult> builder);
}
