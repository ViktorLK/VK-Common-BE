#pragma warning disable MEAI001

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Audio.Internal;

/// <summary>
/// Intercepts text-to-speech inputs and masks PII fail-closed before synthesis (MEA-03, MEA-04).
/// </summary>
internal sealed class PrivacyTextToSpeechClient(
    ITextToSpeechClient innerClient,
    IVKPrivacyFilter privacyFilter)
    : DelegatingTextToSpeechClient(VKGuard.NotNull(innerClient)), IVKStreamingSpeechClient
{
    private readonly IVKPrivacyFilter _privacyFilter = VKGuard.NotNull(privacyFilter);

    public bool SupportsStreaming
        => InnerClient is IVKStreamingSpeechClient { SupportsStreaming: true }
           || InnerClient.GetService(typeof(IVKStreamingSpeechClient)) is IVKStreamingSpeechClient { SupportsStreaming: true };

    public async Task<VKStreamingSpeechResponse> SynthesizeStreamAsync(
        string text,
        TextToSpeechOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var streamingInner = InnerClient as IVKStreamingSpeechClient
            ?? InnerClient.GetService(typeof(IVKStreamingSpeechClient)) as IVKStreamingSpeechClient
            ?? throw new System.NotSupportedException("Inner text-to-speech client does not support streaming.");

        var masked = await MaskFailClosedAsync(text, cancellationToken).ConfigureAwait(false);
        return await streamingInner.SynthesizeStreamAsync(masked, options, cancellationToken).ConfigureAwait(false);
    }

    public override async Task<TextToSpeechResponse> GetAudioAsync(
        string text,
        TextToSpeechOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var masked = await MaskFailClosedAsync(text, cancellationToken).ConfigureAwait(false);
        return await base.GetAudioAsync(masked, options, cancellationToken).ConfigureAwait(false);
    }

    public override async IAsyncEnumerable<TextToSpeechResponseUpdate> GetStreamingAudioAsync(
        string text,
        TextToSpeechOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var masked = await MaskFailClosedAsync(text, cancellationToken).ConfigureAwait(false);
        await foreach (var update in base.GetStreamingAudioAsync(masked, options, cancellationToken).ConfigureAwait(false))
        {
            yield return update;
        }
    }

    private async Task<string> MaskFailClosedAsync(string text, CancellationToken cancellationToken)
    {
        VKGuard.NotNullOrWhiteSpace(text);
        var maskRes = await _privacyFilter.MaskAsync(text, cancellationToken).ConfigureAwait(false);
        if (maskRes.IsFailure || maskRes.Value is null)
        {
            var error = maskRes.IsFailure
                ? maskRes.FirstError
                : VKAIErrors.SafetyViolation("Privacy filter returned an empty result.");
            throw new AISecurityException(error, 1.0f);
        }

        return maskRes.Value.MaskedText;
    }
}
