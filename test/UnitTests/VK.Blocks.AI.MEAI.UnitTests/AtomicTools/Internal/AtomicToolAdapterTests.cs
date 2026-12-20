using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Moq;
using VK.Blocks.AI.MEAI.AtomicTools.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.AtomicTools.Internal;

public sealed class AtomicToolAdapterTests : VKUnitTestBase
{
    private static IVKAtomicTool CreateFakeTool(
        string name,
        string description = "desc",
        string? schema = null,
        Action? onExecute = null)
    {
        return new FakeAtomicTool(name, description, schema, onExecute);
    }

    [Fact]
    public void ToAIFunction_WithValidTool_MapsMetadataAndSchema()
    {
        // Arrange
        var tool = CreateFakeTool("search", "Search tool");

        // Act
        var fn = AtomicToolAdapter.ToAIFunction(tool);

        // Assert
        fn.Name.Should().Be("search");
        fn.Description.Should().Be("Search tool");
        fn.JsonSchema.ValueKind.Should().Be(JsonValueKind.Object);
        fn.JsonSchema.GetProperty("type").GetString().Should().Be("object");
    }

    [Fact]
    public void ToAIFunction_WithInvalidSchema_FallsBackToDefaultObjectSchema()
    {
        // Arrange
        var tool = CreateFakeTool("broken", "Broken schema", "{not-valid-json");

        // Act
        var fn = AtomicToolAdapter.ToAIFunction(tool);

        // Assert
        fn.JsonSchema.GetProperty("type").GetString().Should().Be("object");
    }

    [Fact]
    public async Task ToAIFunction_WhenInvokedWithFilters_ExecutesOnionPipelineInOrder()
    {
        // Arrange
        var callOrder = new List<string>();
        var tool = CreateFakeTool("calc", onExecute: () => callOrder.Add("tool"));
        var filter1 = new FakeAtomicToolFilter(1, "f1", callOrder);
        var filter2 = new FakeAtomicToolFilter(2, "f2", callOrder);

        var fn = AtomicToolAdapter.ToAIFunction(tool, filters: [filter2, filter1]);

        // Act
        var result = await fn.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object?> { ["x"] = 1 }), CancellationToken.None);

        // Assert
        callOrder.Should().ContainInOrder("f1-before", "f2-before", "tool", "f2-after", "f1-after");
        result.Should().NotBeNull();
    }

    [Fact]
    public void AdaptTools_WithExplicitAndEnabledNames_FiltersByEnabledNames()
    {
        // Arrange
        var t1 = CreateFakeTool("alpha");
        var t2 = CreateFakeTool("beta");

        // Act
        var adapted = AtomicToolAdapter.AdaptTools(
            explicitTools: [t1, t2],
            enabledToolNames: ["BETA"]);

        // Assert
        adapted.Should().ContainSingle();
        adapted[0].Name.Should().Be("beta");
    }

    [Fact]
    public void AdaptTools_WithNoExplicitTools_UsesRegisteredToolsFilteredByEnabledNames()
    {
        // Arrange
        var r1 = CreateFakeTool("reg1");
        var r2 = CreateFakeTool("reg2");

        // Act
        var adapted = AtomicToolAdapter.AdaptTools(
            explicitTools: null,
            registeredTools: [r1, r2],
            enabledToolNames: ["reg1"]);

        // Assert
        adapted.Should().ContainSingle();
        adapted[0].Name.Should().Be("reg1");
    }

    private sealed class FakeAtomicTool(string name, string description, string? schema, Action? onExecute) : IVKAtomicTool
    {
        public VKAtomicToolManifest Manifest { get; } = new()
        {
            Metadata = new VKAtomicToolMetadata
            {
                Name = name,
                Description = description
            },
            ParameterSchema = schema ?? "{\"type\":\"object\",\"properties\":{\"q\":{\"type\":\"string\"}}}"
        };

        public Task<VKResult<VKAtomicToolResult>> ExecuteAsync(
            IDictionary<string, object> arguments,
            VKAtomicToolContext context,
            CancellationToken cancellationToken = default)
        {
            onExecute?.Invoke();
            return Task.FromResult(VKResult.Success(new VKAtomicToolResult { Content = "42" }));
        }
    }

    private sealed class FakeAtomicToolFilter(int order, string tag, List<string> callOrder) : IVKAtomicToolFilter
    {
        public int Order => order;

        public async Task<VKResult<VKAtomicToolResult>> InvokeAsync(
            VKAtomicToolInvocationContext context,
            VKAtomicToolExecutionDelegate next,
            CancellationToken cancellationToken = default)
        {
            callOrder.Add($"{tag}-before");
            var res = await next(context, cancellationToken);
            callOrder.Add($"{tag}-after");
            return res;
        }
    }
}
