using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.AI.Synapse;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.IntegrationTests.Fixtures;

internal sealed class TestAIConnectionStore(params VKAIConnection[] connections) : IVKAIConnectionStore
{
    private readonly IReadOnlyList<VKAIConnection> _connections = VKGuard.NotNull(connections);

    public Task<VKResult<IEnumerable<VKAIConnection>>> GetConnectionListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(VKResult.Success<IEnumerable<VKAIConnection>>(_connections));
    }
}
