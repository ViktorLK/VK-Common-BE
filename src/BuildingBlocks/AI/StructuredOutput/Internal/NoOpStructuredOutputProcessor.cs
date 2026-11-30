using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.StructuredOutput.Internal;

/// <summary>
/// Fallback <see cref="IVKStructuredOutputProcessor"/> used when no concrete structured output provider is registered.
/// Fails closed when structured output is explicitly requested ([ARCH-05], [BASE-04]).
/// </summary>
internal sealed class NoOpStructuredOutputProcessor : IVKStructuredOutputProcessor
{
    public bool IsConfigured => false;

    public Task<VKResult<VKStructuredOutputPreparation>> PrepareAsync(
        VKStructuredOutputRequest request,
        VKChatArgs? chatArgs = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);
        return Task.FromResult(VKResult.Failure<VKStructuredOutputPreparation>(VKAIErrors.StructuredOutputNotConfigured));
    }

    public VKResult<VKStructuredOutputResult> Complete(
        string rawResponse,
        VKStructuredOutputPreparation preparation)
    {
        VKGuard.NotNull(preparation);
        return VKResult.Failure<VKStructuredOutputResult>(VKAIErrors.StructuredOutputNotConfigured);
    }
}
