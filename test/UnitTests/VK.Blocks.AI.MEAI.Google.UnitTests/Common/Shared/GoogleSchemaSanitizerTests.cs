using System.Text.Json;
using VK.Blocks.AI.MEAI.Google.Common.Shared;

namespace VK.Blocks.AI.MEAI.Google.UnitTests.Common.Shared;

[Trait("Category", "Unit")]
public sealed class GoogleSchemaSanitizerTests
{
    [Fact]
    public void Sanitize_RemovesUnsupportedRootAndNestedKeywordsAndConvertsOneOfToAnyOf()
    {
        const string raw = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "$id": "urn:vk:sample",
          "type": "object",
          "discriminator": { "propertyName": "kind" },
          "oneOf": [
            { "type": "object", "$id": "branch-1" },
            { "type": "object", "discriminator": { "propertyName": "sub" } }
          ],
          "properties": {
            "items": {
              "type": "array",
              "items": {
                "$schema": "nested-schema",
                "oneOf": [
                  { "type": "string" },
                  { "type": "number" }
                ]
              }
            }
          },
          "$defs": {
            "Child": {
              "$id": "child-id",
              "type": "string"
            }
          }
        }
        """;

        var sanitized = GoogleSchemaSanitizer.Sanitize(raw);

        using var doc = JsonDocument.Parse(sanitized);
        var root = doc.RootElement;
        root.TryGetProperty("$schema", out _).Should().BeFalse();
        root.TryGetProperty("$id", out _).Should().BeFalse();
        root.TryGetProperty("discriminator", out _).Should().BeFalse();
        root.TryGetProperty("oneOf", out _).Should().BeFalse();
        root.TryGetProperty("anyOf", out var rootAnyOf).Should().BeTrue();
        rootAnyOf.GetArrayLength().Should().Be(2);
        rootAnyOf[0].TryGetProperty("$id", out _).Should().BeFalse();
        rootAnyOf[1].TryGetProperty("discriminator", out _).Should().BeFalse();

        var arrayItems = root.GetProperty("properties").GetProperty("items").GetProperty("items");
        arrayItems.TryGetProperty("$schema", out _).Should().BeFalse();
        arrayItems.TryGetProperty("oneOf", out _).Should().BeFalse();
        arrayItems.TryGetProperty("anyOf", out var itemsAnyOf).Should().BeTrue();
        itemsAnyOf.GetArrayLength().Should().Be(2);

        var childDef = root.GetProperty("$defs").GetProperty("Child");
        childDef.TryGetProperty("$id", out _).Should().BeFalse();
        childDef.GetProperty("type").GetString().Should().Be("string");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-valid-json")]
    [InlineData("[1, 2, 3]")]
    public void Sanitize_WhenInputIsBlankInvalidOrNonObject_ReturnsOriginalString(string input)
    {
        GoogleSchemaSanitizer.Sanitize(input).Should().Be(input);
    }
}
