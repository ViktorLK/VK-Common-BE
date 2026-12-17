using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain and operational errors for the Cognition/Attention feature slice.
/// Follows CS.01.
/// </summary>
public static class VKAttentionErrors
{
    public static readonly VKError FilteringFailed =
        VKError.Failure("Cortex.Attention.FilteringFailed", "Failed to arbitrate semantic attention focus.");
}
