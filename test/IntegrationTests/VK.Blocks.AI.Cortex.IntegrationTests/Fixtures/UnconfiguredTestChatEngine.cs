using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.IntegrationTests.Fixtures;

internal sealed class UnconfiguredTestChatEngine : IVKChatEngine
{
    public Task<VKResult<VKChatResponse>> SendAsync(
        IEnumerable<VKChatMessage> messages,
        VKChatArgs? args = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(VKResult.Failure<VKChatResponse>(VKAIErrors.ProviderError));

    public async IAsyncEnumerable<VKResult<VKChatStreamingResponse>> SendStreamingAsync(
        IEnumerable<VKChatMessage> messages,
        VKChatArgs? args = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        yield return VKResult.Failure<VKChatStreamingResponse>(VKAIErrors.ProviderError);
    }
}
