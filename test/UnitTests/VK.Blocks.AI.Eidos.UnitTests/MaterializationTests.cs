using System.Text.Json;
using NSubstitute;
using VK.Blocks.AI.Eidos.Materialization.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.UnitTests;

public sealed class MaterializationTests
{
    private sealed record SamplePayload(string Name, int Score);

    [Fact]
    public void Binder_StrictMode_BindsValidFencedJson()
    {
        var serializer = Substitute.For<IVKJsonSerializer>();
        serializer.Deserialize<SamplePayload>(Arg.Any<string>())
            .Returns(ci => JsonSerializer.Deserialize<SamplePayload>(ci.Arg<string>(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }));

        var binder = new DefaultMaterializationBinder(serializer);

        var result = binder.Bind<SamplePayload>("```json\n{\"name\":\"Koto\",\"score\":99}\n```");

        Assert.True(result.IsSuccess);
        Assert.Equal("Koto", result.Value.Name);
        Assert.Equal(99, result.Value.Score);
    }

    [Fact]
    public void Binder_LenientMode_RepairsTrailingCommaBeforeDeserializing()
    {
        var serializer = Substitute.For<IVKJsonSerializer>();
        serializer.Deserialize<SamplePayload>(Arg.Any<string>())
            .Returns(ci => JsonSerializer.Deserialize<SamplePayload>(ci.Arg<string>(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }));

        var binder = new DefaultMaterializationBinder(serializer);

        var result = binder.Bind<SamplePayload>("{\"name\":\"Koto\",\"score\":99,}", VKMaterializationToleranceMode.Lenient);

        Assert.True(result.IsSuccess);
        Assert.Equal("Koto", result.Value.Name);
    }

    [Fact]
    public void Binder_InvalidToleranceMode_ReturnsFailure()
    {
        var serializer = Substitute.For<IVKJsonSerializer>();
        var binder = new DefaultMaterializationBinder(serializer);

        var result = binder.Bind<SamplePayload>("{\"name\":\"Koto\"}", (VKMaterializationToleranceMode)99);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Validator_ValidatesRequiredPropertiesAndTypeMismatches()
    {
        var validator = new DefaultMaterializationValidator();
        var schema = new VKAIEidosSchema
        {
            SchemaName = "Sample",
            RawJsonSchema = """
                {
                  "type": "object",
                  "properties": {
                    "name": { "type": "string" },
                    "score": { "type": "integer" }
                  },
                  "required": ["name", "score"]
                }
                """,
            RequiredProperties = ["name", "score"],
            Fingerprint = "fp1"
        };

        var ok = validator.Validate("""{"name":"Koto","score":10}""", schema);
        Assert.True(ok.IsSuccess);
        Assert.True(ok.Value.IsValid);

        var missing = validator.Validate("""{"name":"Koto"}""", schema);
        Assert.True(missing.IsSuccess);
        Assert.False(missing.Value.IsValid);
        Assert.Contains(missing.Value.Errors, e => e.Category == VKMaterializationErrorCategory.MissingRequired);

        var syntax = validator.Validate("{broken", schema);
        Assert.True(syntax.IsSuccess);
        Assert.False(syntax.Value.IsValid);
        Assert.Contains(syntax.Value.Errors, e => e.Category == VKMaterializationErrorCategory.Syntax);
    }
}
