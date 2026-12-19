using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace VK.Tools.SourceGenerators.UnitTests;

/// <summary>
/// Helper class to run Source Generators and Analyzers in a controlled Roslyn compilation environment.
/// </summary>
public static class GeneratorTestHelper
{
    private static readonly Lazy<ImmutableArray<MetadataReference>> _coreReferences = new(() =>
    {
        var list = new List<MetadataReference>();
        var baseDir = AppContext.BaseDirectory;
        foreach (var dll in new[] { "VK.Blocks.Core.dll", "VK.Blocks.Validation.dll" })
        {
            var fullPath = Path.Combine(baseDir, dll);
            if (File.Exists(fullPath))
            {
                list.Add(MetadataReference.CreateFromFile(fullPath));
            }
        }

        // Also include trusted platform / NuGet assemblies (Microsoft.Extensions.*, System.ComponentModel.Annotations, etc.)
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa)
        {
            var seen = new HashSet<string>(list.OfType<PortableExecutableReference>().Select(r => Path.GetFileName(r.FilePath ?? "")), StringComparer.OrdinalIgnoreCase);
            foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var name = Path.GetFileName(path);
                if (!seen.Contains(name) &&
                    (name.StartsWith("Microsoft.Extensions.", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("System.ComponentModel.Annotations", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("System.Diagnostics.DiagnosticSource", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("System.Text.Json", StringComparison.OrdinalIgnoreCase)))
                {
                    seen.Add(name);
                    list.Add(MetadataReference.CreateFromFile(path));
                }
            }
        }

        return [.. list];
    });

    /// <summary>
    /// Additional metadata references including VK.Blocks.Core, VK.Blocks.Validation, and Microsoft.Extensions.*.
    /// </summary>
    public static ImmutableArray<MetadataReference> CoreReferences => _coreReferences.Value;

    private static List<MetadataReference> CreateMetadataReferences(IEnumerable<MetadataReference>? extraReferences = null)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var references = new List<MetadataReference>();

        void TryAdd(string location)
        {
            if (string.IsNullOrWhiteSpace(location) || !File.Exists(location)) return;
            var fileName = Path.GetFileName(location);
            if (seen.Add(fileName))
            {
                references.Add(MetadataReference.CreateFromFile(location));
            }
        }

        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!a.IsDynamic && !string.IsNullOrWhiteSpace(a.Location))
            {
                // Avoid auto-loading VK.Blocks.Core unless explicitly requested via extraReferences,
                // so stub-based tests do not collide with real VK.Blocks.Core types.
                var name = a.GetName().Name;
                if (extraReferences is null && (name == "VK.Blocks.Core" || name == "VK.Blocks.Validation"))
                    continue;

                TryAdd(a.Location);
            }
        }

        TryAdd(typeof(object).Assembly.Location);
        TryAdd(typeof(Attribute).Assembly.Location);
        TryAdd(typeof(System.Runtime.CompilerServices.ModuleInitializerAttribute).Assembly.Location);

        if (extraReferences is not null)
        {
            foreach (var extra in extraReferences)
            {
                if (extra is PortableExecutableReference pe && !string.IsNullOrWhiteSpace(pe.FilePath))
                {
                    if (seen.Add(Path.GetFileName(pe.FilePath)))
                    {
                        references.Add(extra);
                    }
                }
                else
                {
                    references.Add(extra);
                }
            }
        }

        return references;
    }

    private static CSharpCompilation CreateCompilation(
        string source,
        string assemblyName,
        NullableContextOptions nullable = NullableContextOptions.Disable,
        IEnumerable<MetadataReference>? extraReferences = null)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest));
        return CSharpCompilation.Create(
            assemblyName: assemblyName,
            syntaxTrees: [syntaxTree],
            references: CreateMetadataReferences(extraReferences),
            options: new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: nullable));
    }

    /// <summary>
    /// Executes a source generator against a given source string and returns the driver for verification.
    /// </summary>
    public static GeneratorDriver RunGenerator(
        string source,
        IIncrementalGenerator generator,
        string assemblyName = "VK.Blocks.TestAssembly",
        IEnumerable<MetadataReference>? extraReferences = null)
    {
        var compilation = CreateCompilation(source, assemblyName, NullableContextOptions.Disable, extraReferences);

        var errors = compilation.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (errors.Count > 0)
        {
            var errorMessage = string.Join("\n", errors.Select(static e => e.ToString()));
            throw new InvalidOperationException($"Compilation failed with {errors.Count} errors:\n{errorMessage}");
        }

        var driver = CSharpGeneratorDriver.Create(generator);
        var runResult = driver.RunGenerators(compilation).GetRunResult();

        var generatorDiagnostics = runResult.Diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (generatorDiagnostics.Count > 0)
        {
            var errorMessage = string.Join("\n", generatorDiagnostics.Select(static e => e.ToString()));
            throw new InvalidOperationException($"Generator failed with {generatorDiagnostics.Count} errors:\n{errorMessage}");
        }

        return driver.RunGenerators(compilation);
    }

    /// <summary>
    /// Executes a source generator without throwing on diagnostics, returning both the generator run result
    /// and the updated output compilation for diagnostic and compile-time verification.
    /// </summary>
    public static (GeneratorDriverRunResult RunResult, Compilation OutputCompilation) RunGeneratorWithDiagnostics(
        string source,
        IIncrementalGenerator generator,
        string assemblyName = "VK.Blocks.TestAssembly",
        IEnumerable<MetadataReference>? extraReferences = null)
    {
        var compilation = CreateCompilation(source, assemblyName, NullableContextOptions.Enable, extraReferences);

        var driver = CSharpGeneratorDriver.Create(generator)
            .RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _);

        return (driver.GetRunResult(), outputCompilation);
    }

    /// <summary>
    /// Executes one or more source generators and asserts that neither the generators nor the resulting
    /// updated compilation produce any error diagnostics.
    /// </summary>
    public static (GeneratorDriverRunResult RunResult, Compilation OutputCompilation) RunAndAssertCompilesCleanly(
        string source,
        string assemblyName = "VK.Blocks.TestAssembly",
        IEnumerable<MetadataReference>? extraReferences = null,
        params IIncrementalGenerator[] generators)
    {
        var compilation = CreateCompilation(source, assemblyName, NullableContextOptions.Enable, extraReferences);

        var driver = CSharpGeneratorDriver.Create(generators.Select(static g => g.AsSourceGenerator()).ToArray())
            .RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _);

        var runResult = driver.GetRunResult();

        var generatorErrors = runResult.Diagnostics
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        Assert.True(
            generatorErrors.Count == 0,
            "Generator reported unexpected errors:\n" + string.Join("\n", generatorErrors));

        var compileErrors = outputCompilation.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        Assert.True(
            compileErrors.Count == 0,
            "Generated code failed to compile:\n" + string.Join("\n", compileErrors));

        return (runResult, outputCompilation);
    }

    /// <summary>
    /// Executes an incremental generator twice (adding an unrelated syntax tree on the second run)
    /// and returns all non-cached output step reasons from the second run.
    /// </summary>
    public static (GeneratorDriverRunResult RunResult, List<(string StepName, IncrementalStepRunReason Reason)> NonCachedOutputs)
        RunIncrementalCheck(
            string source,
            IIncrementalGenerator generator,
            string assemblyName = "VK.Blocks.TestAssembly",
            IEnumerable<MetadataReference>? extraReferences = null)
    {
        var compilation1 = CreateCompilation(source, assemblyName, NullableContextOptions.Enable, extraReferences);
        var options = new GeneratorDriverOptions(
            disabledOutputs: IncrementalGeneratorOutputKind.None,
            trackIncrementalGeneratorSteps: true);

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [generator.AsSourceGenerator()],
            driverOptions: options);

        driver = driver.RunGenerators(compilation1);

        var unrelatedTree = CSharpSyntaxTree.ParseText(
            "namespace __IncrementalCacheCheck__ { internal static class __Unrelated__ { public const int Ping = 1; } }",
            new CSharpParseOptions(LanguageVersion.Latest));
        var compilation2 = compilation1.AddSyntaxTrees(unrelatedTree);

        driver = driver.RunGenerators(compilation2);
        var runResult2 = driver.GetRunResult();

        var genResult = Assert.Single(runResult2.Results);
        var nonCachedOutputs = genResult.TrackedOutputSteps
            .SelectMany(static kvp => kvp.Value.Select(step => (kvp.Key, Step: step)))
            .SelectMany(static x => x.Step.Outputs.Select(o => (x.Key, o.Reason)))
            .Where(static x => x.Reason is not (IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged))
            .ToList();

        return (runResult2, nonCachedOutputs);
    }

    /// <summary>
    /// Executes an incremental generator twice and asserts that all tracked output steps on the second run
    /// are Cached or Unchanged.
    /// </summary>
    public static GeneratorDriverRunResult RunIncrementalAndAssertCached(
        string source,
        IIncrementalGenerator generator,
        string assemblyName = "VK.Blocks.TestAssembly",
        IEnumerable<MetadataReference>? extraReferences = null)
    {
        var (runResult2, nonCachedOutputs) = RunIncrementalCheck(source, generator, assemblyName, extraReferences);

        Assert.True(
            nonCachedOutputs.Count == 0,
            $"Generator '{generator.GetType().Name}' failed incremental cache check; non-cached outputs: " +
            string.Join(", ", nonCachedOutputs.Select(static x => $"{x.StepName}={x.Reason}")));

        return runResult2;
    }

    /// <summary>
    /// Executes a Roslyn DiagnosticAnalyzer against the given source and returns all reported analyzer diagnostics.
    /// </summary>
    public static async Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(
        string source,
        DiagnosticAnalyzer analyzer,
        string assemblyName = "VK.Blocks.TestAssembly",
        IEnumerable<MetadataReference>? extraReferences = null)
    {
        var compilation = CreateCompilation(source, assemblyName, NullableContextOptions.Enable, extraReferences);
        var compilationWithAnalyzers = compilation.WithAnalyzers([analyzer]);
        return await compilationWithAnalyzers.GetAnalyzerDiagnosticsAsync().ConfigureAwait(false);
    }
}
