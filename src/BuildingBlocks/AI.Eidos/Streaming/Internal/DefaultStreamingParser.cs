using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Streaming.Internal;

internal sealed class DefaultStreamingParser(
    VKStreamingOptions options,
    IVKMaterializationValidator validator) : IVKStreamingParser // [AP.01]
{
    private static readonly IReadOnlyDictionary<string, object?> EmptyProps = new Dictionary<string, object?>();

    private readonly VKStreamingOptions _options = VKGuard.NotNull(options);
    private readonly IVKMaterializationValidator _validator = VKGuard.NotNull(validator);

    public async IAsyncEnumerable<VKStreamingChunk> ParseStreamAsync(
        IAsyncEnumerable<string> deltas,
        VKAIEidosSchema schema,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(deltas);
        VKGuard.NotNull(schema);

        var maxBuffer = Math.Max(1024, _options.MaxBufferLength);
        var buffer = new StringBuilder();
        var state = new IncrementalStreamState();
        char? pendingHighSurrogate = null;
        bool bufferOverflowed = false;

        await foreach (var rawDelta in deltas.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (string.IsNullOrEmpty(rawDelta))
            {
                continue;
            }

            var delta = NormalizeSurrogateBoundary(rawDelta, ref pendingHighSurrogate);
            if (delta.Length == 0)
            {
                continue;
            }

            if (!bufferOverflowed)
            {
                if (buffer.Length + delta.Length > maxBuffer)
                {
                    bufferOverflowed = true;
                }
                else
                {
                    int previousLength = buffer.Length;
                    buffer.Append(delta);
                    AdvanceState(buffer, previousLength, state);
                }
            }

            if (bufferOverflowed)
            {
                yield return new VKStreamingChunk
                {
                    ChunkType = VKStreamingChunkType.DeltaPart,
                    DeltaText = delta,
                    AvailableProperties = EmptyProps,
                    IsProvisional = true,
                    IsComplete = false
                };
                continue;
            }

            if (state.InThinking)
            {
                yield return new VKStreamingChunk
                {
                    ChunkType = VKStreamingChunkType.ThinkingPart,
                    DeltaText = delta,
                    AvailableProperties = EmptyProps,
                    IsProvisional = true,
                    IsComplete = false
                };
                continue;
            }

            if (state.JsonStartIndex >= 0 && state.JsonEndIndex > state.JsonStartIndex)
            {
                var candidate = buffer.ToString(state.JsonStartIndex, state.JsonEndIndex - state.JsonStartIndex + 1);
                var availableProps = new Dictionary<string, object?>();
                bool isValid = TryParseCompletedJson(candidate, availableProps, schema);

                if (isValid)
                {
                    var valRes = _validator.Validate(candidate, schema);
                    isValid = valRes.IsSuccess && valRes.Value.IsValid;
                }

                yield return new VKStreamingChunk
                {
                    ChunkType = isValid ? VKStreamingChunkType.TextPart : VKStreamingChunkType.DeltaPart,
                    DeltaText = delta,
                    AvailableProperties = availableProps,
                    IsProvisional = !isValid,
                    IsComplete = isValid
                };
                continue;
            }

            if (state.JsonStartIndex >= 0)
            {
                var availableProps = new Dictionary<string, object?>();
                if (_options.EnableSpeculativeClosing && state.OpenBraces.Count > 0)
                {
                    var partialSlice = buffer.ToString(state.JsonStartIndex, buffer.Length - state.JsonStartIndex);
                    TrySpeculativeCloseAndExtract(partialSlice, state, availableProps, schema);
                }

                yield return new VKStreamingChunk
                {
                    ChunkType = VKStreamingChunkType.DeltaPart,
                    DeltaText = delta,
                    AvailableProperties = availableProps,
                    IsProvisional = true,
                    IsComplete = false
                };
                continue;
            }

            yield return new VKStreamingChunk
            {
                ChunkType = VKStreamingChunkType.TextPart,
                DeltaText = delta,
                AvailableProperties = EmptyProps,
                IsProvisional = true,
                IsComplete = false
            };
        }
    }

    private static string NormalizeSurrogateBoundary(string rawDelta, ref char? pendingHighSurrogate)
    {
        var text = rawDelta;
        if (pendingHighSurrogate.HasValue)
        {
            text = string.Concat(pendingHighSurrogate.Value, text);
            pendingHighSurrogate = null;
        }

        if (text.Length > 0 && char.IsHighSurrogate(text[^1]))
        {
            pendingHighSurrogate = text[^1];
            text = text[..^1];
        }

        return text;
    }

    private static void AdvanceState(StringBuilder buffer, int startIndex, IncrementalStreamState state)
    {
        for (int i = startIndex; i < buffer.Length; i++)
        {
            char c = buffer[i];

            if (!state.InString)
            {
                if (!state.InThinking && EndsWithTag(buffer, i, "<think>"))
                {
                    state.InThinking = true;
                    continue;
                }

                if (state.InThinking)
                {
                    if (EndsWithTag(buffer, i, "</think>"))
                    {
                        state.InThinking = false;
                    }
                    continue;
                }
            }

            if (state.JsonEndIndex >= 0)
            {
                continue;
            }

            if (state.JsonStartIndex < 0)
            {
                if (c is '{' or '[')
                {
                    state.JsonStartIndex = i;
                    state.OpenBraces.Push(c);
                }
                continue;
            }

            if (state.InString)
            {
                if (state.Escaped)
                {
                    state.Escaped = false;
                }
                else if (c == '\\')
                {
                    state.Escaped = true;
                }
                else if (c == '"')
                {
                    state.InString = false;
                }
                continue;
            }

            if (c == '"')
            {
                state.InString = true;
            }
            else if (c is '{' or '[')
            {
                state.OpenBraces.Push(c);
            }
            else if (c is '}' or ']')
            {
                if (state.OpenBraces.Count > 0 &&
                    ((c == '}' && state.OpenBraces.Peek() == '{') || (c == ']' && state.OpenBraces.Peek() == '[')))
                {
                    state.OpenBraces.Pop();
                    if (state.OpenBraces.Count == 0)
                    {
                        state.JsonEndIndex = i;
                    }
                }
            }
        }
    }

    private static bool EndsWithTag(StringBuilder buffer, int endIndex, string tag)
    {
        if (endIndex + 1 < tag.Length)
        {
            return false;
        }

        int start = endIndex - tag.Length + 1;
        for (int j = 0; j < tag.Length; j++)
        {
            if (char.ToLowerInvariant(buffer[start + j]) != tag[j])
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParseCompletedJson(
        string candidate,
        Dictionary<string, object?> availableProps,
        VKAIEidosSchema schema)
    {
        try
        {
            using var doc = JsonDocument.Parse(candidate);
            ExtractTopLevelProperties(doc.RootElement, availableProps);
            FilterNoiseProperties(availableProps, schema);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void TrySpeculativeCloseAndExtract(
        string partialSlice,
        IncrementalStreamState state,
        Dictionary<string, object?> availableProps,
        VKAIEidosSchema schema)
    {
        var sb = new StringBuilder(partialSlice.Length + state.OpenBraces.Count + 4);
        sb.Append(partialSlice);

        if (state.InString)
        {
            // Trim trailing incomplete backslash or incomplete \uXXXX escape sequence before closing string.
            TrimIncompleteEscape(sb);
            sb.Append('"');
        }

        // Trim trailing whitespace, colons, or commas outside strings by stripping incomplete tail tokens.
        var candidateBase = TrimIncompleteTrailingSyntax(sb.ToString());
        var closed = new StringBuilder(candidateBase.Length + state.OpenBraces.Count + 2);
        closed.Append(candidateBase);

        foreach (var opener in state.OpenBraces)
        {
            closed.Append(opener == '{' ? '}' : ']');
        }

        if (TryParseObject(closed.ToString(), availableProps))
        {
            FilterNoiseProperties(availableProps, schema);
            return;
        }

        // Fallback: if we were in the middle of a property key (e.g. `{"a":1,"ke`), drop back to last ',' outside string.
        int lastComma = FindLastTopLevelSeparator(partialSlice, ',');
        if (lastComma > 0)
        {
            var truncated = new StringBuilder(partialSlice[..lastComma]);
            foreach (var opener in state.OpenBraces)
            {
                truncated.Append(opener == '{' ? '}' : ']');
            }

            if (TryParseObject(truncated.ToString(), availableProps))
            {
                FilterNoiseProperties(availableProps, schema);
            }
        }
    }

    private static void TrimIncompleteEscape(StringBuilder sb)
    {
        if (sb.Length == 0)
        {
            return;
        }

        // Count consecutive trailing backslashes; odd count means dangling escape.
        int backslashes = 0;
        for (int i = sb.Length - 1; i >= 0 && sb[i] == '\\'; i--)
        {
            backslashes++;
        }

        if (backslashes % 2 == 1)
        {
            sb.Length--;
            return;
        }

        // Check for incomplete \uXXXX at end (e.g. \u, \u1, \u12, \u123)
        int maxLookback = Math.Min(5, sb.Length);
        for (int offset = 2; offset <= maxLookback; offset++)
        {
            int idx = sb.Length - offset;
            if (sb[idx] == '\\' && idx + 1 < sb.Length && sb[idx + 1] == 'u')
            {
                int hexCount = sb.Length - (idx + 2);
                if (hexCount < 4)
                {
                    sb.Length = idx;
                }
                break;
            }
        }
    }

    private static string TrimIncompleteTrailingSyntax(string text)
    {
        var span = text.AsSpan().TrimEnd();
        while (span.Length > 0 && (span[^1] == ',' || span[^1] == ':'))
        {
            if (span[^1] == ':')
            {
                return string.Concat(span, "null");
            }
            span = span[..^1].TrimEnd();
        }
        return span.ToString();
    }

    private static int FindLastTopLevelSeparator(string text, char separator)
    {
        bool inString = false;
        bool escaped = false;
        int lastIdx = -1;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }

            if (c == '"') inString = true;
            else if (c == separator) lastIdx = i;
        }

        return lastIdx;
    }

    private static bool TryParseObject(string json, Dictionary<string, object?> availableProps)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            ExtractTopLevelProperties(doc.RootElement, availableProps);
            return availableProps.Count > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void ExtractTopLevelProperties(JsonElement root, Dictionary<string, object?> availableProps)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in root.EnumerateObject())
            {
                availableProps[prop.Name] = prop.Value.Clone();
            }
        }
        else if (root.ValueKind == JsonValueKind.Array)
        {
            availableProps["$items"] = root.Clone();
        }
    }

    private static void FilterNoiseProperties(Dictionary<string, object?> availableProps, VKAIEidosSchema schema)
    {
        if (schema.RequiredProperties.Count > 0 && availableProps.Count > 0 && !availableProps.ContainsKey("$items"))
        {
            bool hasMatchingProperty = schema.RequiredProperties.Any(availableProps.ContainsKey);
            if (!hasMatchingProperty && availableProps.Count < schema.RequiredProperties.Count)
            {
                availableProps.Clear();
            }
        }
    }

    private sealed class IncrementalStreamState
    {
        public bool InThinking { get; set; }
        public int JsonStartIndex { get; set; } = -1;
        public int JsonEndIndex { get; set; } = -1;
        public bool InString { get; set; }
        public bool Escaped { get; set; }
        public Stack<char> OpenBraces { get; } = new();
    }
}
