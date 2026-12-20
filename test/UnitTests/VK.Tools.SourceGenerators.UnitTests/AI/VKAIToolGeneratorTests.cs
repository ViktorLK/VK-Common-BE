using System.Linq;
using FluentAssertions;
using VK.Tools.SourceGenerators.AI;

namespace VK.Tools.SourceGenerators.UnitTests.AI;

public sealed class VKAIToolGeneratorTests
{
    private const string AIToolStubs = """
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VK.Blocks.Core
{
    public sealed record VKError(string Code, string Description);
    public sealed class VKResult<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
        public T Value { get; init; } = default!;
        public VKError Error { get; init; } = new("None", "");
        public static VKResult<T> Success(T value) => new() { IsSuccess = true, Value = value };
        public static VKResult<T> Failure(VKError error) => new() { IsSuccess = false, Error = error };
    }

    public static class VKGuard
    {
        public static T NotNull<T>(T value) => value;
    }
}

namespace VK.Blocks.AI
{
    public enum VKToolApprovalMode { Auto = 0, Prompt = 1, Manual = 2 }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class VKAIToolAttribute : Attribute
    {
        public VKAIToolAttribute(string? name = null, string? description = null)
        {
            Name = name;
            Description = description;
        }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Category { get; set; }
        public string[]? Tags { get; set; }
        public bool IsReadOnly { get; set; }
        public bool IsDestructive { get; set; }
        public bool IsIdempotent { get; set; }
        public bool IsOpenWorld { get; set; }
        public bool IsConcurrencySafe { get; set; } = true;
        public VKToolApprovalMode ApprovalMode { get; set; } = VKToolApprovalMode.Auto;
        public int TimeoutMilliseconds { get; set; }
    }

    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class VKAIToolParameterAttribute : Attribute
    {
        public VKAIToolParameterAttribute(string? description = null) => Description = description;
        public string? Description { get; set; }
    }

    public sealed class VKAtomicToolMetadata
    {
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string? Category { get; set; }
        public IReadOnlyList<string> Tags { get; set; } = Array.Empty<string>();
        public bool IsReadOnly { get; set; }
        public bool IsDestructive { get; set; }
        public bool IsIdempotent { get; set; }
        public bool IsOpenWorld { get; set; }
        public bool IsConcurrencySafe { get; set; }
        public VKToolApprovalMode ApprovalMode { get; set; }
        public TimeSpan? Timeout { get; set; }
    }

    public sealed class VKAtomicToolManifest
    {
        public VKAtomicToolMetadata Metadata { get; set; } = new();
        public string ParametersJsonSchema { get; set; } = "{}";
    }

    public sealed class VKToolExecutionContext { }

    public sealed class VKAtomicToolResult
    {
        public bool IsSuccess { get; init; }
        public string? Output { get; init; }
        public string? ErrorMessage { get; init; }
        public static VKAtomicToolResult Success(string? output = null) => new() { IsSuccess = true, Output = output };
        public static VKAtomicToolResult Failure(string error) => new() { IsSuccess = false, ErrorMessage = error };
    }

    public interface IVKAtomicTool
    {
        VKAtomicToolManifest Manifest { get; }
        Task<VKAtomicToolResult> ExecuteAsync(string argumentsJson, VKToolExecutionContext context, CancellationToken ct = default);
    }
}
""";

    [Fact]
    public void Generate_ClassLevelAsyncToolWithDiverseParameters_EmitsWrapperAndSchema()
    {
        const string source = AIToolStubs + """
namespace VK.Blocks.Sample.Tools
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using VK.Blocks.AI;
    using VK.Blocks.Core;

    public enum SearchMode { Fast = 0, Deep = 1 }

    [VKAITool("search_docs", "Searches documentation", Category = "Search", Tags = new[] { "docs", "rag" }, IsReadOnly = true, IsIdempotent = true)]
    public sealed class SearchDocsTool
    {
        public Task<VKResult<string>> ExecuteAsync(
            [VKAIToolParameter("Search query string")] string query,
            int limit = 10,
            bool? includeArchived = null,
            SearchMode mode = SearchMode.Fast,
            List<string>? tags = null,
            VKToolExecutionContext? execCtx = null,
            CancellationToken ct = default)
        {
            return Task.FromResult(VKResult<string>.Success(query));
        }
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKAIToolGenerator(),
            assemblyName: "VK.Blocks.Sample");

        runResult.Diagnostics.Should().NotContain(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();

        generated.Should().Contain("class SearchDocsToolGeneratedAtomicTool : IVKAtomicTool");
        generated.Should().Contain("Name = \"search_docs\"");
        generated.Should().Contain("Category = \"Search\"");
        generated.Should().Contain("IsReadOnly = true");
        generated.Should().Contain("query");
        generated.Should().Contain("limit");
        generated.Should().Contain("includeArchived");
        generated.Should().Contain("mode");
    }

    [Fact]
    public void Generate_MethodLevelStaticSyncTool_EmitsWrapperWithoutInstanceField()
    {
        const string source = AIToolStubs + """
namespace VK.Blocks.Sample.Tools
{
    using VK.Blocks.AI;

    public static class MathTools
    {
        [VKAITool("add_numbers", "Adds two numbers", IsDestructive = false, IsOpenWorld = false, ApprovalMode = VKToolApprovalMode.Prompt)]
        public static int Add(int a, int b) => a + b;
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKAIToolGenerator(),
            assemblyName: "VK.Blocks.Sample");

        runResult.Diagnostics.Should().NotContain(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();

        generated.Should().Contain("class MathTools_AddGeneratedAtomicTool : IVKAtomicTool");
        generated.Should().NotContain("_instance");
        generated.Should().Contain("Name = \"add_numbers\"");
        generated.Should().Contain("MathTools.Add(");
    }
}
