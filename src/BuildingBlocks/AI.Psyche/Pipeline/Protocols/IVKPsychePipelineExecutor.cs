using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche;

/// <summary>
/// Entry point for executing the Psyche behavior pipeline chain.
/// Follows CS.01, CS.03.
/// </summary>
public interface IVKPsychePipelineExecutor : IVKPipelineExecutor<VKPsycheContext, VKPsycheResponse>
{
    /// <summary>
    /// Executes Before stages, streams the terminal chat engine, and runs After stages upon clean completion.
    /// </summary>
    async IAsyncEnumerable<VKResult<VKPsycheStreamingChunk>> ExecuteStreamingAsync(
        VKPsycheContext context,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return VKResult.Failure<VKPsycheStreamingChunk>(VKPipelineErrors.StreamingNotSupported);
        await System.Threading.Tasks.Task.CompletedTask.ConfigureAwait(false);
    }
}
