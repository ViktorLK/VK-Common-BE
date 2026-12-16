using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain protocol for applying the semantic attention spotlight to filter, prioritize,
/// and distill multi-source candidates into an active focus set while preserving mandatory instructions ([CTX-10]).
/// Follows CS.01, CS.03, and AP.01.
/// </summary>
public interface IVKAttentionFilter
{
    /// <summary>
    /// Filters and ranks the provided candidate information items into a crystallized attention focus.
    /// </summary>
    Task<VKResult<VKAttentionFocus>> FocusAsync(
        string input,
        IEnumerable<VKAttentionItem> candidates,
        VKAttentionArgs? args = null,
        CancellationToken cancellationToken = default);
}
