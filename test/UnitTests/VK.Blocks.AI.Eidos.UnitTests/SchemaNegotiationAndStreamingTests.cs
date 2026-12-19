using System.ComponentModel;
using VK.Blocks.AI.Eidos.Materialization.Internal;
using VK.Blocks.AI.Eidos.Negotiation.Internal;
using VK.Blocks.AI.Eidos.Schema.Internal;
using VK.Blocks.AI.Eidos.Streaming.Internal;

namespace VK.Blocks.AI.Eidos.UnitTests;

public sealed class SchemaNegotiationAndStreamingTests
{
    [Description("Companion emotion state")]
    private sealed record EmotionContract
    {
        [Description("Facial expression key")]
        public required string Expression { get; init; }
        public int Weight { get; init; }
    }

    [Fact]
    public void SchemaFactory_FromType_CachesAndInjectsDescriptions()
    {
        var factory = new DefaultSchemaFactory(new VKSchemaOptions { EnableSchemaCache = true });

        var first = factory.FromType<EmotionContract>("emotion_v1");
        var second = factory.FromType<EmotionContract>("emotion_v1");

        Assert.Same(first, second);
        Assert.Equal("emotion_v1", first.SchemaName);
        Assert.Contains("Facial expression key", first.RawJsonSchema);
        Assert.False(string.IsNullOrWhiteSpace(first.Fingerprint));
    }

    [Fact]
    public void DynamicSchemaBuilder_BuildsSchemaWithRequiredAndEnumFields()
    {
        var builder = new VKDynamicSchemaBuilder()
            .AddString("mode", "Interaction mode", required: true, enumValues: ["companion", "tech"])
            .AddNumber("confidence", "Score", required: true)
            .AddBoolean("active", required: false);

        var schema = builder.BuildSchema("routing_decision");

        Assert.Equal("routing_decision", schema.SchemaName);
        Assert.Contains("mode", schema.RequiredProperties);
        Assert.Contains("confidence", schema.RequiredProperties);
        Assert.Contains("companion", schema.RawJsonSchema);
    }

    [Fact]
    public void ContractNegotiator_RejectsStructuredOutputWhenUnsupported_AllowsExplicitPromptJson()
    {
        var negotiator = new DefaultContractNegotiator(new VKNegotiationOptions());
        var schema = new VKDynamicSchemaBuilder().AddString("text", required: true).BuildSchema("s1");
        var contract = new VKAIEidosResponseContract { ContractId = "c1", ContractName = "c1", Description = "test", Schema = schema };
        var unsupportedCaps = new VKNegotiationCapabilities
        {
            ModelId = "legacy-model",
            StructuredOutputCapability = VKModelCapabilityState.Unsupported
        };

        var failed = negotiator.Negotiate(contract, unsupportedCaps, VKAIEidosExpressionMode.StructuredOutput);
        Assert.True(failed.IsFailure);

        var promptJson = negotiator.Negotiate(contract, unsupportedCaps, VKAIEidosExpressionMode.PromptJson);
        Assert.True(promptJson.IsSuccess);
        Assert.Equal(VKAIEidosExpressionMode.PromptJson, promptJson.Value.SelectedMode);
    }

    [Fact]
    public async Task StreamingParser_SeparatesThinkingSpeculativelyClosesAndCompletesValidJson()
    {
        var validator = new DefaultMaterializationValidator();
        var parser = new DefaultStreamingParser(new VKStreamingOptions { EnableSpeculativeClosing = true }, validator);
        var schema = new VKDynamicSchemaBuilder()
            .AddString("dialogue", required: true)
            .AddString("expression", required: true)
            .BuildSchema("companion");

        static async IAsyncEnumerable<string> StreamDeltas()
        {
            yield return "<think>planning";
            yield return " response</think>";
            yield return "{\"dialogue\":\"Hello";
            yield return " world\",\"expression\":\"smile\"}";
            await Task.CompletedTask;
        }

        var chunks = new List<VKStreamingChunk>();
        await foreach (var chunk in parser.ParseStreamAsync(StreamDeltas(), schema))
        {
            chunks.Add(chunk);
        }

        Assert.Contains(chunks, c => c.ChunkType == VKStreamingChunkType.ThinkingPart);
        Assert.Contains(chunks, c => c.ChunkType == VKStreamingChunkType.DeltaPart && c.AvailableProperties.ContainsKey("dialogue"));
        var finalChunk = chunks[^1];
        Assert.True(finalChunk.IsComplete);
        Assert.False(finalChunk.IsProvisional);
        Assert.True(finalChunk.AvailableProperties.ContainsKey("expression"));
    }
}
