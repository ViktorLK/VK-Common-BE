using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.ML.Tokenizers;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Tokenics.Counting.Internal;

/// <summary>
/// Production-grade BPE tokenizer and token counter powered by <see cref="TiktokenTokenizer"/>.
/// Caches shared <c>o200k_base</c> and <c>cl100k_base</c> encoding instances process-wide (CS.04)
/// and uses span-based counting to avoid intermediate token-ID allocations on the hot path.
/// </summary>
internal sealed class DefaultTokenCounter : IVKTokenCounter, IVKTokenizer
{
    private const string O200kBaseEncoding = "o200k_base";
    private const string Cl100kBaseEncoding = "cl100k_base";

    private static readonly Lazy<TiktokenTokenizer?> O200kTokenizer = new(
        static () => TryCreateEncoding(O200kBaseEncoding),
        LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<TiktokenTokenizer?> Cl100kTokenizer = new(
        static () => TryCreateEncoding(Cl100kBaseEncoding),
        LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly float _estimationMultiplier;

    public DefaultTokenCounter(VKCountingOptions? options = null)
    {
        float multiplier = options?.EstimationMultiplier ?? 1.0f;
        _estimationMultiplier = multiplier > 0f && float.IsFinite(multiplier) ? multiplier : 1.0f;
    }

    /// <inheritdoc />
    public int CountTokens(string text, string? modelId = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var (tokenizer, isExactOpenAIFamily) = ResolveTokenizer(modelId);
        if (tokenizer is null)
        {
            return EstimateFallback(text, _estimationMultiplier);
        }

        int rawCount = tokenizer.CountTokens(text.AsSpan());
        if (!isExactOpenAIFamily && Math.Abs(_estimationMultiplier - 1.0f) > 0.0001f)
        {
            return Math.Max(1, (int)Math.Ceiling(rawCount * _estimationMultiplier));
        }

        return rawCount;
    }

    /// <inheritdoc />
    public IReadOnlyList<int> Encode(string text, string? modelId = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<int>();
        }

        var (tokenizer, _) = ResolveTokenizer(modelId);
        if (tokenizer is null)
        {
            return Array.Empty<int>();
        }

        return tokenizer.EncodeToIds(text.AsSpan());
    }

    /// <inheritdoc />
    public string Decode(IEnumerable<int> tokens, string? modelId = null)
    {
        VKGuard.NotNull(tokens);

        var (tokenizer, _) = ResolveTokenizer(modelId);
        if (tokenizer is null)
        {
            return string.Empty;
        }

        return tokenizer.Decode(tokens) ?? string.Empty;
    }

    internal static (TiktokenTokenizer? Tokenizer, bool IsExactOpenAIFamily) ResolveTokenizer(string? modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return (O200kTokenizer.Value, true);
        }

        var normalized = modelId.AsSpan().Trim();
        int slashIndex = normalized.LastIndexOf('/');
        if (slashIndex >= 0 && slashIndex + 1 < normalized.Length)
        {
            normalized = normalized[(slashIndex + 1)..];
        }

        if (IsCl100kModel(normalized))
        {
            return (Cl100kTokenizer.Value ?? O200kTokenizer.Value, true);
        }

        if (IsO200kModel(normalized))
        {
            return (O200kTokenizer.Value, true);
        }

        // Non-OpenAI models (e.g., Gemini, Claude, DeepSeek, Llama) default to o200k_base as a high-accuracy multilingual BPE proxy.
        return (O200kTokenizer.Value, false);
    }

    private static bool IsCl100kModel(ReadOnlySpan<char> model)
    {
        if (model.StartsWith("gpt-3.5", StringComparison.OrdinalIgnoreCase) ||
            model.StartsWith("text-embedding-ada-002", StringComparison.OrdinalIgnoreCase) ||
            model.StartsWith("text-embedding-3", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Legacy gpt-4 / gpt-4-turbo / gpt-4-32k / gpt-4-0613 (exclude gpt-4o, gpt-4.1, gpt-4.5)
        if (model.Equals("gpt-4", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (model.StartsWith("gpt-4-", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static bool IsO200kModel(ReadOnlySpan<char> model)
    {
        return model.StartsWith("gpt-4o", StringComparison.OrdinalIgnoreCase) ||
               model.StartsWith("chatgpt-4o", StringComparison.OrdinalIgnoreCase) ||
               model.StartsWith("gpt-4.1", StringComparison.OrdinalIgnoreCase) ||
               model.StartsWith("gpt-4.5", StringComparison.OrdinalIgnoreCase) ||
               model.StartsWith("gpt-5", StringComparison.OrdinalIgnoreCase) ||
               model.StartsWith("gpt-6", StringComparison.OrdinalIgnoreCase) ||
               model.StartsWith("o1", StringComparison.OrdinalIgnoreCase) ||
               model.StartsWith("o3", StringComparison.OrdinalIgnoreCase) ||
               model.StartsWith("o4", StringComparison.OrdinalIgnoreCase);
    }

    private static TiktokenTokenizer? TryCreateEncoding(string encodingName)
    {
        try
        {
            return TiktokenTokenizer.CreateForEncoding(encodingName);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static int EstimateFallback(string text, float multiplier)
    {
        int baseEstimate = Math.Max(1, (text.Length + 3) / 4);
        return Math.Max(1, (int)Math.Ceiling(baseEstimate * multiplier));
    }
}
