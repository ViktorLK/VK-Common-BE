using VK.Blocks.AI.Eidos;

namespace VK.Blocks.AI.Eidos.UnitTests;

public sealed class JsonBlockExtractorAndCacheTests
{
    [Fact]
    public void ExtractJsonBlock_PreservesValidJsonContainingThinkTagsInsideString()
    {
        const string validJson = """{"message":"<think>keep me</think> and ```json```"}""";

        var extracted = JsonBlockExtractor.ExtractJsonBlock(validJson);

        Assert.Equal(validJson, extracted);
    }

    [Fact]
    public void ExtractJsonBlock_StripsThinkingAndExtractsLastValidMarkdownFence()
    {
        const string raw = """
            <think>Let me reason first...</think>
            Here is a bad example:
            ```json
            {invalid
            ```
            And here is the real answer:
            ```json
            {"emotion":"happy","intensity":8}
            ```
            """;

        var extracted = JsonBlockExtractor.ExtractJsonBlock(raw);

        Assert.Equal("""{"emotion":"happy","intensity":8}""", extracted);
    }

    [Fact]
    public void RepairLocalJsonSyntax_StripsUtf8BomAndTrailingCommasOutsideStrings()
    {
        const string raw = "\uFEFF{\"a\": [1, 2, ,], \"b\": \"keep,comma,]\",}";

        var repaired = JsonBlockExtractor.RepairLocalJsonSyntax(raw);

        Assert.True(JsonBlockExtractor.IsValidJson(repaired));
        Assert.Contains("\"b\": \"keep,comma,]\"", repaired);
    }

    [Fact]
    public void BoundedCache_EvictsLeastRecentlyUsedEntryWhenCapacityExceeded()
    {
        var cache = new BoundedCache<string, int>(maxEntries: 2, StringComparer.Ordinal);
        cache.Set("a", 1);
        cache.Set("b", 2);

        // Touch "a" so "b" becomes LRU
        Assert.True(cache.TryGetValue("a", out var aVal));
        Assert.Equal(1, aVal);

        cache.Set("c", 3);

        Assert.True(cache.TryGetValue("a", out _));
        Assert.True(cache.TryGetValue("c", out _));
        Assert.False(cache.TryGetValue("b", out _));
    }

    [Fact]
    public void BoundedCache_GetOrAdd_ReturnsExistingValueWithoutOverwriting()
    {
        var cache = new BoundedCache<string, string>(maxEntries: 4);
        var first = cache.GetOrAdd("k1", _ => "v1");
        var second = cache.GetOrAdd("k1", _ => "v2");

        Assert.Equal("v1", first);
        Assert.Equal("v1", second);
    }
}
