using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche;

/// <summary>
/// The spine mental pipeline. Executes registered psyche stages supporting both serial and parallel pipeline.
/// Follows CS.01, CS.03.
/// </summary>
public interface IVKPsychePipeline : IVKPipeline<VKPsycheRequest, VKPsycheResponse>
{
    /// <summary>
    /// Executes the prompt assembly (Before stages), streams the LLM response, and runs After stages upon clean completion.
    /// </summary>
    async IAsyncEnumerable<VKResult<VKPsycheStreamingChunk>> ExecuteStreamingAsync(
        VKPsycheRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return VKResult.Failure<VKPsycheStreamingChunk>(VKPipelineErrors.StreamingNotSupported);
        await System.Threading.Tasks.Task.CompletedTask.ConfigureAwait(false);
    }
}
