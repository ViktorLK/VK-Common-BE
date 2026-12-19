using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace VK.Tools.Analyzers;

/// <summary>
/// Enforces AP.04 (ADR-021) by prohibiting <c>IOptions&lt;T&gt;</c> and <c>IOptionsSnapshot&lt;T&gt;</c>
/// wrappers around <c>IVKBlockOptions</c> implementations in parameters, fields, properties, and DI lookups.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DirectBlockOptionsInjectionAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(VKAnalyzerDescriptors.WrappedBlockOptionsUsage);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(compilationContext =>
        {
            if (string.Equals(compilationContext.Compilation.AssemblyName, "VK.Blocks.Core", StringComparison.Ordinal))
            {
                return;
            }

            var iBlockOptions = compilationContext.Compilation.GetTypeByMetadataName("VK.Blocks.Core.IVKBlockOptions");
            var iOptions = compilationContext.Compilation.GetTypeByMetadataName("Microsoft.Extensions.Options.IOptions`1");
            var iOptionsSnapshot = compilationContext.Compilation.GetTypeByMetadataName("Microsoft.Extensions.Options.IOptionsSnapshot`1");

            if (iBlockOptions is null || (iOptions is null && iOptionsSnapshot is null))
            {
                return;
            }

            compilationContext.RegisterSymbolAction(
                symbolContext => AnalyzeMethod(symbolContext, iBlockOptions, iOptions, iOptionsSnapshot),
                SymbolKind.Method);

            compilationContext.RegisterSymbolAction(
                symbolContext => AnalyzeFieldOrProperty(symbolContext, iBlockOptions, iOptions, iOptionsSnapshot),
                SymbolKind.Field,
                SymbolKind.Property);

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, iBlockOptions, iOptions, iOptionsSnapshot),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeMethod(
        SymbolAnalysisContext context,
        INamedTypeSymbol iBlockOptions,
        INamedTypeSymbol? iOptions,
        INamedTypeSymbol? iOptionsSnapshot)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (method.IsImplicitlyDeclared)
        {
            return;
        }

        foreach (var param in method.Parameters)
        {
            if (param.Locations.Length > 0 &&
                TryGetWrappedBlockOptionsType(param.Type, iBlockOptions, iOptions, iOptionsSnapshot, out var wrapperName, out var innerName))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    VKAnalyzerDescriptors.WrappedBlockOptionsUsage,
                    param.Locations[0],
                    wrapperName,
                    innerName));
            }
        }
    }

    private static void AnalyzeFieldOrProperty(
        SymbolAnalysisContext context,
        INamedTypeSymbol iBlockOptions,
        INamedTypeSymbol? iOptions,
        INamedTypeSymbol? iOptionsSnapshot)
    {
        var symbol = context.Symbol;
        if (symbol.IsImplicitlyDeclared || symbol.Locations.Length == 0)
        {
            return;
        }

        var type = symbol switch
        {
            IFieldSymbol field => field.Type,
            IPropertySymbol property => property.Type,
            _ => null,
        };

        if (type is not null &&
            TryGetWrappedBlockOptionsType(type, iBlockOptions, iOptions, iOptionsSnapshot, out var wrapperName, out var innerName))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                VKAnalyzerDescriptors.WrappedBlockOptionsUsage,
                symbol.Locations[0],
                wrapperName,
                innerName));
        }
    }

    private static void AnalyzeInvocation(
        OperationAnalysisContext context,
        INamedTypeSymbol iBlockOptions,
        INamedTypeSymbol? iOptions,
        INamedTypeSymbol? iOptionsSnapshot)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var targetMethod = invocation.TargetMethod;
        if (!targetMethod.IsGenericMethod || targetMethod.TypeArguments.Length != 1)
        {
            return;
        }

        if (targetMethod.Name is not ("GetService" or "GetRequiredService" or "GetKeyedService" or "GetRequiredKeyedService"))
        {
            return;
        }

        if (TryGetWrappedBlockOptionsType(targetMethod.TypeArguments[0], iBlockOptions, iOptions, iOptionsSnapshot, out var wrapperName, out var innerName))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                VKAnalyzerDescriptors.WrappedBlockOptionsUsage,
                invocation.Syntax.GetLocation(),
                wrapperName,
                innerName));
        }
    }

    private static bool TryGetWrappedBlockOptionsType(
        ITypeSymbol type,
        INamedTypeSymbol iBlockOptions,
        INamedTypeSymbol? iOptions,
        INamedTypeSymbol? iOptionsSnapshot,
        out string wrapperDisplayName,
        out string innerTypeName)
    {
        if (type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named)
        {
            var originalDef = named.OriginalDefinition;
            var isTargetWrapper =
                (iOptions is not null && SymbolEqualityComparer.Default.Equals(originalDef, iOptions)) ||
                (iOptionsSnapshot is not null && SymbolEqualityComparer.Default.Equals(originalDef, iOptionsSnapshot));

            if (isTargetWrapper)
            {
                var innerType = named.TypeArguments[0];
                if (ImplementsBlockOptions(innerType, iBlockOptions))
                {
                    wrapperDisplayName = $"{named.Name}<{innerType.Name}>";
                    innerTypeName = innerType.Name;
                    return true;
                }
            }
        }

        wrapperDisplayName = string.Empty;
        innerTypeName = string.Empty;
        return false;
    }

    private static bool ImplementsBlockOptions(ITypeSymbol type, INamedTypeSymbol iBlockOptions)
    {
        if (SymbolEqualityComparer.Default.Equals(type, iBlockOptions))
        {
            return true;
        }

        foreach (var iface in type.AllInterfaces)
        {
            if (SymbolEqualityComparer.Default.Equals(iface, iBlockOptions))
            {
                return true;
            }
        }

        if (type is ITypeParameterSymbol typeParam)
        {
            foreach (var constraint in typeParam.ConstraintTypes)
            {
                if (ImplementsBlockOptions(constraint, iBlockOptions))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
