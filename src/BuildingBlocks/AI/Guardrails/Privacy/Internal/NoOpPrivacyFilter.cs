using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Guardrails.Privacy.Internal;

/// <summary>
/// Neutral pass-through fallback <see cref="IVKPrivacyFilter"/> registered by default when Privacy is not enabled.
/// </summary>
internal sealed class NoOpPrivacyFilter : IVKPrivacyFilter
{
    public Task<VKResult<VKPrivacyMaskingResult>> MaskAsync(string text, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(text);
        return Task.FromResult(VKResult.Success(new VKPrivacyMaskingResult(text, [])));
    }
}
