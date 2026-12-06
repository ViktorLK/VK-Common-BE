using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Chat.Internal;

/// <summary>
/// Instance-owned bounded LRU cache for translated provider JSON schemas ([BASE-02], [DNA-05], [AP.01]).
/// </summary>
internal sealed class ResponseSchemaCache
{
    private const int MaxEntries = 1024;
    private readonly BoundedLruCache<string, JsonElement> _cache = new(MaxEntries, StringComparer.Ordinal);

    public JsonElement GetOrTranslate(
        string rawSchema,
        VKAIProviderType? effectiveProvider,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters)
    {
        VKGuard.NotNullOrWhiteSpace(rawSchema);

        var cacheKey = $"{effectiveProvider?.ToString() ?? "Default"}:{rawSchema}";
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var cloned = TranslateUncached(rawSchema, effectiveProvider, providerAdapters);
        _cache.TryAdd(cacheKey, cloned, out var finalValue);
        return finalValue;
    }

    internal static JsonElement TranslateUncached(
        string rawSchema,
        VKAIProviderType? effectiveProvider,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters)
    {
        var adapter = effectiveProvider.HasValue
            ? providerAdapters?.FirstOrDefault(a => a.Provider == effectiveProvider.Value)
            : null;
        var translated = adapter?.TranslateResponseSchema(rawSchema) ?? rawSchema;

        using var doc = JsonDocument.Parse(translated);
        return doc.RootElement.Clone();
    }
}
