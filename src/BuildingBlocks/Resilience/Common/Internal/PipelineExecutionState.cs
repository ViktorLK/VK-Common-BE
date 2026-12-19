using System.Threading;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience.Common.Internal;

// [AP.01] sealed
internal sealed class PipelineExecutionState
{
    public PipelineExecutionState(
        VKResilienceContext vkContext,
        PollyResultAdapter resultAdapter,
        CancellationToken callerCancellationToken)
    {
        VKContext = VKGuard.NotNull(vkContext);
        ResultAdapter = VKGuard.NotNull(resultAdapter);
        CallerCancellationToken = callerCancellationToken;
    }

    public VKResilienceContext VKContext { get; }

    public PollyResultAdapter ResultAdapter { get; }

    public CancellationToken CallerCancellationToken { get; }
}
