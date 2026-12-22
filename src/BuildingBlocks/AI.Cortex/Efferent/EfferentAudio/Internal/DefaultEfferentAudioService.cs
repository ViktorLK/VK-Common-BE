using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VK.Blocks.AI.Cortex.EfferentAudio.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentAudio.Internal;

internal sealed class DefaultEfferentAudioService : IVKEfferentAudioService
{
    private const string StrongTerminators = "。？！.?!\n";
    private const string WeakTerminators = "，,、；;：:";

    private readonly IVKSpeechEngine _speechEngine;
    private readonly VKEfferentAudioOptions _options;
    private readonly IVKSpeechTextNormalizer _normalizer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DefaultEfferentAudioService> _logger;

    public DefaultEfferentAudioService(
        IVKSpeechEngine speechEngine,
        VKEfferentAudioOptions? options = null,
        IVKSpeechTextNormalizer? normalizer = null,
        TimeProvider? timeProvider = null,
        ILogger<DefaultEfferentAudioService>? logger = null)
    {
        _speechEngine = VKGuard.NotNull(speechEngine);
        _options = options ?? new VKEfferentAudioOptions();
        _normalizer = normalizer ?? new DefaultSpeechTextNormalizer();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<DefaultEfferentAudioService>.Instance;
    }

    public async Task<VKResult<Stream>> SynthesizeAsync(string text, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(text);

        var detailed = await SynthesizeDetailedAsync(text, args: null, cancellationToken).ConfigureAwait(false);
        return detailed.IsFailure
            ? VKResult.Failure<Stream>(detailed.Errors)
            : VKResult.Success(detailed.Value.CreateStream());
    }

    public async Task<VKResult<VKEfferentAudioOutput>> SynthesizeDetailedAsync(
        string text,
        VKEfferentAudioArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(text);
        cancellationToken.ThrowIfCancellationRequested();

        var merged = args.Merge(_options);
        var normalized = _normalizer.Normalize(text, merged);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return VKResult.Failure<VKEfferentAudioOutput>(EfferentAudioErrors.EmptyText);
        }

        var speechArgs = BuildSpeechArgs(merged);
        var contentType = ResolveContentType(merged.AudioFormat);
        var segments = SplitIntoBoundedSegments(normalized, Math.Max(1, merged.MaxTextLength));

        var startTs = _timeProvider.GetTimestamp();
        using var combined = new MemoryStream();
        var totalChars = 0;
        var metadata = new Dictionary<string, object>(StringComparer.Ordinal);

        foreach (var segment in segments)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = await _speechEngine.GenerateSpeechAsync(segment, speechArgs, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                EfferentAudioDiagnostics.SynthesisFailed(_logger, result.FirstError.Code);
                return VKResult.Failure<VKEfferentAudioOutput>(result.Errors);
            }

            await using (result.Value.Stream.ConfigureAwait(false))
            {
                await result.Value.Stream.CopyToAsync(combined, cancellationToken).ConfigureAwait(false);
            }

            totalChars += result.Value.CharacterCount > 0 ? result.Value.CharacterCount : segment.Length;
            foreach (var kvp in result.Value.Metadata)
            {
                metadata[kvp.Key] = kvp.Value;
            }
        }

        if (metadata.TryGetValue("contentType", out var providerContentTypeObj) &&
            providerContentTypeObj is string providerContentType &&
            !string.IsNullOrWhiteSpace(providerContentType))
        {
            contentType = providerContentType;
        }

        var bytes = combined.ToArray();
        var elapsedMs = _timeProvider.GetElapsedTime(startTs).TotalMilliseconds;
        EfferentAudioDiagnostics.SynthesisCompleted(_logger, elapsedMs, totalChars, bytes.Length, segments.Count);

        return VKResult.Success(new VKEfferentAudioOutput
        {
            AudioData = bytes,
            ContentType = contentType,
            Voice = merged.DefaultVoice,
            CharacterCount = totalChars,
            Metadata = metadata
        });
    }

    public async Task<VKResult<VKEfferentAudioStreamResult>> SynthesizeStreamAsync(
        string text,
        VKEfferentAudioArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(text);
        cancellationToken.ThrowIfCancellationRequested();

        var merged = args.Merge(_options);
        var normalized = _normalizer.Normalize(text, merged);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return VKResult.Failure<VKEfferentAudioStreamResult>(EfferentAudioErrors.EmptyText);
        }

        var speechArgs = BuildSpeechArgs(merged);
        var result = await _speechEngine.SynthesizeStreamAsync(normalized, speechArgs, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            EfferentAudioDiagnostics.SynthesisFailed(_logger, result.FirstError.Code);
            return VKResult.Failure<VKEfferentAudioStreamResult>(result.Errors);
        }

        var contentType = ResolveContentType(merged.AudioFormat);
        if (result.Value.Metadata.TryGetValue("contentType", out var providerContentTypeObj) &&
            providerContentTypeObj is string providerContentType &&
            !string.IsNullOrWhiteSpace(providerContentType))
        {
            contentType = providerContentType;
        }

#pragma warning disable CA2000 // Ownership of VKEfferentAudioStreamResult is transferred to the caller
        return VKResult.Success(new VKEfferentAudioStreamResult
        {
            AudioStream = result.Value.Stream,
            ContentType = contentType,
            Voice = merged.DefaultVoice,
            CharacterCount = result.Value.CharacterCount > 0 ? result.Value.CharacterCount : normalized.Length,
            Metadata = result.Value.Metadata
        });
#pragma warning restore CA2000
    }

    public async IAsyncEnumerable<VKResult<VKEfferentAudioChunk>> StreamSynthesizeAsync(
        IAsyncEnumerable<string> textDeltas,
        VKEfferentAudioArgs? args = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(textDeltas);

        var merged = args.Merge(_options);
        var speechArgs = BuildSpeechArgs(merged);
        var contentType = ResolveContentType(merged.AudioFormat);
        var minFirstChars = Math.Max(1, merged.StreamingMinFirstSentenceChars);
        var maxBufferChars = Math.Max(minFirstChars, merged.StreamingMaxBufferChars);

        var buffer = new StringBuilder();
        var sequenceIndex = 0;
        var sentenceIndex = 0;
        var inCodeFence = false;

        await foreach (var delta in textDeltas.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (string.IsNullOrEmpty(delta))
            {
                continue;
            }

            buffer.Append(delta);

            while (TryExtractNextSentence(buffer, sentenceIndex == 0, minFirstChars, maxBufferChars, ref inCodeFence, out var rawSentence))
            {
                var speakable = _normalizer.Normalize(rawSentence, merged);
                if (string.IsNullOrWhiteSpace(speakable))
                {
                    continue;
                }

                var currentSentenceIndex = sentenceIndex++;
                await foreach (var chunkResult in SynthesizeSentenceChunksAsync(
                    speakable,
                    speechArgs,
                    contentType,
                    currentSentenceIndex,
                    isFinalSentence: false,
                    cancellationToken).ConfigureAwait(false))
                {
                    if (chunkResult.IsFailure)
                    {
                        yield return chunkResult;
                        yield break;
                    }

                    yield return VKResult.Success(chunkResult.Value with { SequenceIndex = sequenceIndex++ });
                }
            }
        }

        var emittedFinal = false;
        if (buffer.Length > 0)
        {
            var trailing = _normalizer.Normalize(buffer.ToString(), merged);
            if (!string.IsNullOrWhiteSpace(trailing))
            {
                var finalSentenceIndex = sentenceIndex++;
                await foreach (var chunkResult in SynthesizeSentenceChunksAsync(
                    trailing,
                    speechArgs,
                    contentType,
                    finalSentenceIndex,
                    isFinalSentence: true,
                    cancellationToken).ConfigureAwait(false))
                {
                    if (chunkResult.IsFailure)
                    {
                        yield return chunkResult;
                        yield break;
                    }

                    if (chunkResult.Value.IsFinal)
                    {
                        emittedFinal = true;
                    }

                    yield return VKResult.Success(chunkResult.Value with { SequenceIndex = sequenceIndex++ });
                }
            }
        }

        if (!emittedFinal && sequenceIndex > 0)
        {
            yield return VKResult.Success(new VKEfferentAudioChunk
            {
                AudioBytes = [],
                ContentType = contentType,
                SequenceIndex = sequenceIndex++,
                SentenceIndex = Math.Max(0, sentenceIndex - 1),
                IsSentenceFinal = true,
                IsFinal = true
            });
        }
    }

    private async IAsyncEnumerable<VKResult<VKEfferentAudioChunk>> SynthesizeSentenceChunksAsync(
        string sentence,
        VKSpeechArgs speechArgs,
        string contentType,
        int sentenceIndex,
        bool isFinalSentence,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        byte[]? pending = null;

        await foreach (var chunkResult in _speechEngine.StreamSpeechAsync(sentence, speechArgs, cancellationToken).ConfigureAwait(false))
        {
            if (chunkResult.IsFailure)
            {
                EfferentAudioDiagnostics.SynthesisFailed(_logger, chunkResult.FirstError.Code);
                yield return VKResult.Failure<VKEfferentAudioChunk>(chunkResult.Errors);
                yield break;
            }

            if (chunkResult.Value.Length == 0)
            {
                continue;
            }

            if (pending is not null)
            {
                yield return VKResult.Success(new VKEfferentAudioChunk
                {
                    AudioBytes = pending,
                    ContentType = contentType,
                    SentenceIndex = sentenceIndex,
                    IsSentenceFinal = false,
                    IsFinal = false
                });
            }

            pending = chunkResult.Value;
        }

        if (pending is not null)
        {
            yield return VKResult.Success(new VKEfferentAudioChunk
            {
                AudioBytes = pending,
                ContentType = contentType,
                SentenceIndex = sentenceIndex,
                IsSentenceFinal = true,
                IsFinal = isFinalSentence
            });
        }
    }

    private static bool TryExtractNextSentence(
        StringBuilder buffer,
        bool isFirstSentence,
        int minFirstChars,
        int maxBufferChars,
        ref bool inCodeFence,
        out string sentence)
    {
        sentence = string.Empty;
        if (buffer.Length == 0)
        {
            return false;
        }

        var current = buffer.ToString();

        // Track fenced code blocks so we don't prematurely emit half-fences or speak code lines.
        while (true)
        {
            var fenceIndex = current.IndexOf("```", StringComparison.Ordinal);
            if (inCodeFence)
            {
                if (fenceIndex < 0)
                {
                    if (buffer.Length >= maxBufferChars * 4)
                    {
                        buffer.Clear();
                        inCodeFence = false;
                    }
                    return false;
                }

                // Closing fence found: drop the fenced block and continue scanning remaining text.
                buffer.Remove(0, fenceIndex + 3);
                inCodeFence = false;
                current = buffer.ToString();
                if (current.Length == 0)
                {
                    return false;
                }
                continue;
            }

            if (fenceIndex < 0)
            {
                break;
            }

            if (fenceIndex > 0)
            {
                sentence = current[..fenceIndex];
                buffer.Remove(0, fenceIndex);
                return true;
            }

            // Fence starts at index 0: check if a matching closing fence is already in buffer.
            var closeIndex = current.IndexOf("```", 3, StringComparison.Ordinal);
            if (closeIndex >= 0)
            {
                buffer.Remove(0, closeIndex + 3);
                current = buffer.ToString();
                if (current.Length == 0)
                {
                    return false;
                }
                continue;
            }

            buffer.Remove(0, 3);
            inCodeFence = true;
            return false;
        }

        var splitAt = -1;

        for (var i = 0; i < current.Length; i++)
        {
            var ch = current[i];
            if (StrongTerminators.Contains(ch))
            {
                splitAt = i + 1;
                break;
            }

            if (isFirstSentence && i + 1 >= minFirstChars && WeakTerminators.Contains(ch))
            {
                splitAt = i + 1;
                break;
            }
        }

        if (splitAt < 0 && current.Length >= maxBufferChars)
        {
            splitAt = current.Length;
        }

        if (splitAt <= 0)
        {
            return false;
        }

        sentence = current[..splitAt];
        buffer.Remove(0, splitAt);
        return true;
    }

    private static int CountOccurrences(string text, string pattern)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(pattern, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += pattern.Length;
        }

        return count;
    }

    private static List<string> SplitIntoBoundedSegments(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return [text];
        }

        var segments = new List<string>();
        var offset = 0;

        while (offset < text.Length)
        {
            var remaining = text.Length - offset;
            if (remaining <= maxLength)
            {
                segments.Add(text[offset..].Trim());
                break;
            }

            var splitAt = -1;
            var searchEnd = offset + maxLength;
            for (var i = searchEnd - 1; i > offset; i--)
            {
                if (StrongTerminators.Contains(text[i]) || WeakTerminators.Contains(text[i]) || char.IsWhiteSpace(text[i]))
                {
                    splitAt = i + 1;
                    break;
                }
            }

            if (splitAt <= offset)
            {
                splitAt = searchEnd;
            }

            var slice = text[offset..splitAt].Trim();
            if (slice.Length > 0)
            {
                segments.Add(slice);
            }

            offset = splitAt;
        }

        return segments;
    }

    private static VKSpeechArgs BuildSpeechArgs(VKEfferentAudioOptions merged)
        => new()
        {
            Provider = merged.Provider,
            ModelId = merged.ModelId,
            Voice = merged.DefaultVoice,
            AudioFormat = merged.AudioFormat,
            Speed = merged.Speed,
            Pitch = merged.Pitch,
            Style = merged.Style
        };

    internal static string ResolveContentType(string? audioFormat)
        => audioFormat?.Trim().ToLowerInvariant() switch
        {
            "wav" => "audio/wav",
            "opus" => "audio/opus",
            "ogg" => "audio/ogg",
            "flac" => "audio/flac",
            "aac" => "audio/aac",
            "pcm" => "audio/pcm",
            _ => "audio/mpeg"
        };
}
