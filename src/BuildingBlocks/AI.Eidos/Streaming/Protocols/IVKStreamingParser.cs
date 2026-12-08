using System.Collections.Generic;
using System.Threading;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Protocol for incremental streaming parsing of JSON chunks.
/// Complies with [AP.03], [BB.01], and [EID-06].
/// </summary>
public interface IVKStreamingParser
{
    IAsyncEnumerable<VKStreamingChunk> ParseStreamAsync(
        IAsyncEnumerable<string> deltas,
        VKAIEidosSchema schema,
        CancellationToken cancellationToken = default);
}
