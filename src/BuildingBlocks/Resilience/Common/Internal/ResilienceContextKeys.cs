using System.Threading;
using Polly;

namespace VK.Blocks.Resilience.Common.Internal;

internal static class ResilienceContextKeys
{
    public static readonly ResiliencePropertyKey<PipelineExecutionState> ExecutionState = new("VK.Resilience.ExecutionState");

    public static void SetExecutionState(
        ResilienceContext pollyContext,
        VKResilienceContext vkContext,
        PollyResultAdapter resultAdapter,
        CancellationToken callerCancellationToken)
    {
        pollyContext.Properties.Set(
            ExecutionState,
            new PipelineExecutionState(vkContext, resultAdapter, callerCancellationToken));
    }

    public static VKResilienceContext GetVKContext(ResilienceContext context)
    {
        if (context.Properties.TryGetValue(ExecutionState, out PipelineExecutionState? state))
        {
            return state.VKContext;
        }

        string operationKey = string.IsNullOrWhiteSpace(context.OperationKey) ? "default" : context.OperationKey;
        return VKResilienceContext.Create(operationKey);
    }

    public static PollyResultAdapter GetResultAdapter(ResilienceContext context) =>
        context.Properties.TryGetValue(ExecutionState, out PipelineExecutionState? state)
            ? state.ResultAdapter
            : PollyResultAdapter.Void;

    public static bool IsCallerCanceled(ResilienceContext context) =>
        context.Properties.TryGetValue(ExecutionState, out PipelineExecutionState? state)
            ? state.CallerCancellationToken.IsCancellationRequested
            : context.CancellationToken.IsCancellationRequested;
}
