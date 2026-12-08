using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain and operational errors for the AI.Cortex building block.
/// Follows CS.01.
/// </summary>
public static class VKCortexErrors
{
    public static readonly VKError SessionNotFound =
        VKError.NotFound("Cortex.SessionNotFound", "The requested session thread was not found.");

    public static readonly VKError SessionExpired =
        VKError.Validation("Cortex.SessionExpired", "The session has expired due to idle timeout or boundary transition.");

    public static readonly VKError OrchestrationFailed =
        VKError.Failure("Cortex.OrchestrationFailed", "Failed to orchestrate dialogue turn execution.");

    public static readonly VKError ConsolidationFailed =
        VKError.Failure("Cortex.ConsolidationFailed", "Post-session multi-block consolidation coordination failed.");

    public static readonly VKError ErasureIncomplete =
        VKError.Failure("Cortex.ErasureIncomplete", "Cross-store compliance erasure did not complete across all stores and must be replayed.");

    public static readonly VKError StreamingNotSupported =
        VKError.Validation("Cortex.StreamingNotSupported", "The configured chat turn orchestrator does not support streaming execution.");

    public static VKError CreateDtoBindingFailed(string dtoTypeName) =>
        VKError.Validation("Cortex.DtoBindingFailed", dtoTypeName);
}
