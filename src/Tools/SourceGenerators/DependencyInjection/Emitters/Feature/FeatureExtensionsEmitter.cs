using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using VK.Tools.SourceGenerators.DependencyInjection.Models;
using VK.Tools.SourceGenerators.Extensions;
using VK.Tools.SourceGenerators.Utilities;

namespace VK.Tools.SourceGenerators.DependencyInjection.Emitters.Feature;

internal static class FeatureExtensionsEmitter
{
    public static void Emit(
        SourceProductionContext ctx,
        ImmutableArray<FeatureTarget> targets,
        string? assemblyName,
        Type generatorType)
    {
        if (!VKBlockGeneratorGuard.ShouldExecute(generatorType, assemblyName))
            return;

        if (targets.IsDefaultOrEmpty)
            return;

        var targetInfos = targets.Select(t =>
        {
            var ns = t.Identity.BuilderTypeFullName.Replace("global::", "");
            var lastDot = ns.LastIndexOf('.');
            var blockNamespace = lastDot > -1 ? ns.Substring(0, lastDot) : ns;

            var interfaceName = ns.Split('.').Last();
            var baseBuilderName = interfaceName.StartsWith("IVK") ? interfaceName.Substring(3) : (interfaceName.StartsWith("I") ? interfaceName.Substring(1) : interfaceName);
            if (baseBuilderName.EndsWith("Builder"))
            {
                baseBuilderName = baseBuilderName.Substring(0, baseBuilderName.Length - 7);
            }
            var extensionsClassName = $"VK{baseBuilderName}BuilderExtensions";

            return new { Target = t, BlockNamespace = blockNamespace, ExtensionsClassName = extensionsClassName, BaseBuilderName = baseBuilderName };
        });

        var groups = targetInfos.GroupBy(x => x.ExtensionsClassName);

        foreach (var group in groups)
        {
            var extensionsClassName = group.Key;
            var first = group.First();
            var blockNamespace = first.BlockNamespace;
            var baseBuilderName = first.BaseBuilderName;
            var builderTypeFullName = first.Target.Identity.BuilderTypeFullName;

            // Skip generation if the extension class already exists in the compilation and is NOT partial
            if (group.Any(x => x.Target.IsManualExtensionsClassNonPartial))
            {
                continue;
            }

            var sb = SourceCodeBuilder.CreateWithHeader();
            sb.AppendLine("using System;");
            sb.AppendLine("using VK.Blocks.Core;");
            sb.AppendLine();
            sb.AppendLine($"namespace {blockNamespace};");
            sb.AppendLine();
            sb.AppendLine("/// <summary>");
            sb.AppendLine($"/// Automatically generated builder extension methods for {baseBuilderName}.");
            sb.AppendLine("/// </summary>");
            sb.AppendLine($"public static partial class {extensionsClassName}");
            sb.AppendLine("{");

            var sortedFeatures = group.Select(x => x.Target).OrderBy(t => t.Identity.FeatureName).ToList();

            foreach (var target in sortedFeatures)
            {
                // Skip if the specific AddVK{FeatureName} method is already manually defined in the class
                if (target.HasManualAddMethod)
                {
                    continue;
                }

                sb.AppendLine("    /// <summary>");
                sb.AppendLine($"    /// Adds the {target.Identity.FeatureName} feature.");
                sb.AppendLine("    /// </summary>");
                sb.AppendLine($"    public static {target.Identity.BuilderTypeFullName} AddVK{target.Identity.FeatureName}(");
                sb.AppendLine($"        this {target.Identity.BuilderTypeFullName} builder,");
                sb.AppendLine($"        Func<{target.Options.FullNamespace}.{target.Options.ClassName}, {target.Options.FullNamespace}.{target.Options.ClassName}>? transform = null)");
                sb.AppendLine("    {");
                sb.AppendLine("        VKGuard.NotNull(builder);");
                
                var parentBlockName = target.Parent.BlockTypeFullName.Split('.').Last();
                if (parentBlockName.EndsWith("Block"))
                    parentBlockName = parentBlockName.Substring(0, parentBlockName.Length - 5);
                if (parentBlockName.StartsWith("VK"))
                    parentBlockName = parentBlockName.Substring(2);
                var isBlockOptions = target.Options.ClassName == $"VK{parentBlockName}Options";
                
                var lastDotIndex = target.Parent.BlockTypeFullName.LastIndexOf('.');
                var rootNamespace = lastDotIndex > 0 ? target.Parent.BlockTypeFullName.Substring(0, lastDotIndex) : target.Identity.Namespace;
                if (rootNamespace.StartsWith("global::"))
                {
                    rootNamespace = rootNamespace.Substring(8);
                }
                var featureClassName = isBlockOptions ? $"{target.Identity.FeatureName}Block" : $"{target.Identity.FeatureName}Feature";
                sb.AppendLine($"        global::{rootNamespace}.{featureClassName}.Register(builder, transform);");
                sb.AppendLine("        return builder;");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            // Check if AddVK{BaseBuilderName}DefaultFeatures is already manually defined
            var defaultFeaturesMethodName = $"AddVK{baseBuilderName}DefaultFeatures";
            bool hasManualDefaultFeatures = group.Any(x => x.Target.HasManualDefaultFeatures);

            if (!hasManualDefaultFeatures)
            {
                sb.AppendLine("    /// <summary>");
                sb.AppendLine($"    /// Automatically enables all standard features for {baseBuilderName}.");
                sb.AppendLine("    /// </summary>");
                sb.AppendLine($"    public static {builderTypeFullName} {defaultFeaturesMethodName}(this {builderTypeFullName} builder)");
                sb.AppendLine("    {");
                sb.AppendLine("        VKGuard.NotNull(builder);");
                sb.AppendLine("        return builder");

                var defaultFeatures = sortedFeatures.Where(t => t.RegisterByDefault).ToList();
                if (defaultFeatures.Count > 0)
                {
                    for (int i = 0; i < defaultFeatures.Count; i++)
                    {
                        var target = defaultFeatures[i];
                        sb.AppendLine($"            .AddVK{target.Identity.FeatureName}()" + (i == defaultFeatures.Count - 1 ? ";" : ""));
                    }
                }
                else
                {
                    sb.AppendLine("            ;");
                }
                sb.AppendLine("    }");
            }

            // Emit AddVK{BaseBuilderName}BlockWithDefaultFeatures if this builder belongs to a [VKBlockMarker] block
            if (group.Any(x => x.Target.HasBlockMarkerType))
            {
                var withDefaultFeaturesMethodName = $"AddVK{baseBuilderName}BlockWithDefaultFeatures";
                bool hasManualWithDefaultFeatures = group.Any(x => x.Target.HasManualWithDefaultFeatures);

                if (!hasManualWithDefaultFeatures)
                {
                    sb.AppendLine();
                    sb.AppendLine("    /// <summary>");
                    sb.AppendLine($"    /// Adds the {baseBuilderName} building block services and enables all standard features.");
                    sb.AppendLine("    /// </summary>");
                    sb.AppendLine($"    public static {builderTypeFullName} {withDefaultFeaturesMethodName}(");
                    sb.AppendLine("        this global::Microsoft.Extensions.DependencyInjection.IServiceCollection services,");
                    sb.AppendLine("        global::Microsoft.Extensions.Configuration.IConfiguration configuration,");
                    sb.AppendLine($"        Func<global::{blockNamespace}.VK{baseBuilderName}Options, global::{blockNamespace}.VK{baseBuilderName}Options>? transform = null)");
                    sb.AppendLine("    {");
                    sb.AppendLine("        VKGuard.NotNull(services);");
                    sb.AppendLine("        VKGuard.NotNull(configuration);");
                    sb.AppendLine($"        return services.AddVK{baseBuilderName}Block(configuration, transform).{defaultFeaturesMethodName}();");
                    sb.AppendLine("    }");
                }
            }

            sb.AppendLine("}");

            ctx.AddSource($"{extensionsClassName}.g.cs", sb.ToString());
        }
    }
}
