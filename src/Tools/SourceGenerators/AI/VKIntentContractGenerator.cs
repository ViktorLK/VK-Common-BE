using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using VK.Tools.SourceGenerators.AI.Internal;
using VK.Tools.SourceGenerators.Diagnostics;
using VK.Tools.SourceGenerators.Extensions;

namespace VK.Tools.SourceGenerators.AI;

/// <summary>
/// Incremental Roslyn source generator for <c>[VKIntentContract]</c> records.
/// Performs compile-time contract validation (VK1301–VK1306) and emits reflection-free
/// <c>IVKIntentPlan&lt;TIntent&gt;</c> implementations ([DNA-02], [BASE-03]).
/// </summary>
[Generator]
public sealed class VKIntentContractGenerator : IIncrementalGenerator
{
    private const string ContractAttributeFullName = "VK.Blocks.AI.Cortex.VKIntentContractAttribute";
    private const string QuestionAttributeFullName = "VK.Blocks.AI.Cortex.VKIntentQuestionAttribute";
    private const string ChoiceAttributeFullName = "VK.Blocks.AI.Cortex.VKIntentChoiceAttribute";
    private const string GenerateAttributeFullName = "VK.Blocks.AI.Cortex.VKIntentGenerateAttribute";
    private const string ContractInterfacePrefix = "VK.Blocks.AI.Cortex.IVKIntentContract<";

    // Mirror VKIntentKind values
    private const int KindYesNo = 0;
    private const int KindChoice = 1;
    private const int KindScore = 2;

    // Mirror VKIntentRole values
    private const int RoleNone = 0;
    private const int RoleReplyGate = 1;
    private const int RoleRecallGate = 2;
    private const int RoleToolGate = 3;
    private const int RoleQueryCue = 4;
    private const int RoleRoutingProfile = 5;

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var targets = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ContractAttributeFullName,
                predicate: static (node, _) => node is RecordDeclarationSyntax or ClassDeclarationSyntax,
                transform: static (ctx, ct) => Transform(ctx, ct))
            .WhereNotNull();

        context.RegisterSourceOutput(targets, static (spc, target) => Execute(spc, target));
    }

    private static IntentContractTargetInfo? Transform(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        if (context.TargetSymbol is not INamedTypeSymbol typeSymbol)
        {
            return null;
        }

        ct.ThrowIfCancellationRequested();

        var diagnostics = new List<IntentDiagnosticInfo>();
        var typeLocation = GetLocationParts(typeSymbol.Locations.FirstOrDefault());

        var isPartial = context.TargetNode is TypeDeclarationSyntax tds
            && tds.Modifiers.Any(static m => m.IsKind(SyntaxKind.PartialKeyword));
        var isRecord = typeSymbol.IsRecord;
        var isSealed = typeSymbol.IsSealed;

        var implementsContract = typeSymbol.AllInterfaces.Any(i =>
            i.ToDisplayString().StartsWith(ContractInterfacePrefix, StringComparison.Ordinal));

        if (!isRecord || !isSealed || !isPartial || !implementsContract)
        {
            diagnostics.Add(new IntentDiagnosticInfo(
                "VK1301",
                typeLocation.FilePath,
                typeLocation.TextSpan,
                typeLocation.LineSpan,
                [typeSymbol.Name]));
        }

        var properties = typeSymbol.GetMembers().OfType<IPropertySymbol>()
            .Where(static p => !p.IsStatic && p.DeclaredAccessibility == Accessibility.Public)
            .ToList();

        var boolPropertyNames = new HashSet<string>(
            properties
                .Where(static p => p.Type.SpecialType == SpecialType.System_Boolean)
                .Select(static p => p.Name),
            StringComparer.Ordinal);

        var questions = new List<IntentQuestionInfo>();
        var generators = new List<IntentGenerateInfo>();

        foreach (var prop in properties)
        {
            ct.ThrowIfCancellationRequested();

            var questionAttr = FindAttribute(prop, QuestionAttributeFullName);
            var generateAttr = FindAttribute(prop, GenerateAttributeFullName);
            var propLocation = GetLocationParts(prop.Locations.FirstOrDefault());

            if (questionAttr is not null && generateAttr is not null)
            {
                diagnostics.Add(new IntentDiagnosticInfo(
                    "VK1306",
                    propLocation.FilePath,
                    propLocation.TextSpan,
                    propLocation.LineSpan,
                    [prop.Name]));
                continue;
            }

            if (questionAttr is not null)
            {
                var kindValue = questionAttr.ConstructorArguments.Length > 0 && questionAttr.ConstructorArguments[0].Value is not null
                    ? Convert.ToInt32(questionAttr.ConstructorArguments[0].Value, CultureInfo.InvariantCulture)
                    : KindYesNo;

                var roleValue = RoleNone;
                var minConfidence = 0.5;
                var instructions = string.Empty;

                foreach (var named in questionAttr.NamedArguments)
                {
                    switch (named.Key)
                    {
                        case "Role" when named.Value.Value is not null:
                            roleValue = Convert.ToInt32(named.Value.Value, CultureInfo.InvariantCulture);
                            break;
                        case "MinConfidence" when named.Value.Value is not null:
                            minConfidence = Convert.ToDouble(named.Value.Value, CultureInfo.InvariantCulture);
                            break;
                        case "Instructions":
                            instructions = named.Value.Value as string ?? string.Empty;
                            break;
                    }
                }

                if (minConfidence is < 0.0 or > 1.0 || double.IsNaN(minConfidence))
                {
                    diagnostics.Add(new IntentDiagnosticInfo(
                        "VK1305",
                        propLocation.FilePath,
                        propLocation.TextSpan,
                        propLocation.LineSpan,
                        [prop.Name, minConfidence.ToString(CultureInfo.InvariantCulture)]));
                }

                ValidateRolePropertyType(prop, roleValue, propLocation, diagnostics);

                var choices = new List<IntentChoiceOptionInfo>();
                if (kindValue is KindChoice or KindScore)
                {
                    if (prop.Type is not INamedTypeSymbol enumType || enumType.TypeKind != TypeKind.Enum)
                    {
                        diagnostics.Add(new IntentDiagnosticInfo(
                            "VK1304",
                            propLocation.FilePath,
                            propLocation.TextSpan,
                            propLocation.LineSpan,
                            [prop.Type.Name, prop.Name, "<not an enum>"]));
                    }
                    else
                    {
                        foreach (var field in enumType.GetMembers().OfType<IFieldSymbol>().Where(static f => f.IsConst))
                        {
                            var choiceAttr = FindAttribute(field, ChoiceAttributeFullName);
                            var desc = choiceAttr?.ConstructorArguments.FirstOrDefault().Value as string;
                            if (choiceAttr is null || string.IsNullOrWhiteSpace(desc))
                            {
                                diagnostics.Add(new IntentDiagnosticInfo(
                                    "VK1304",
                                    propLocation.FilePath,
                                    propLocation.TextSpan,
                                    propLocation.LineSpan,
                                    [enumType.Name, prop.Name, field.Name]));
                            }
                            else
                            {
                                choices.Add(new IntentChoiceOptionInfo(field.Name, desc!));
                            }
                        }
                    }
                }

                questions.Add(new IntentQuestionInfo(
                    PropertyName: prop.Name,
                    PropertyTypeFullName: prop.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    KindValue: kindValue,
                    RoleValue: roleValue,
                    MinConfidence: minConfidence,
                    Instructions: instructions,
                    Choices: choices));
            }
            else if (generateAttr is not null)
            {
                var roleValue = RoleNone;
                string? whenProp = null;
                var instructions = string.Empty;

                foreach (var named in generateAttr.NamedArguments)
                {
                    switch (named.Key)
                    {
                        case "Role" when named.Value.Value is not null:
                            roleValue = Convert.ToInt32(named.Value.Value, CultureInfo.InvariantCulture);
                            break;
                        case "When":
                            whenProp = named.Value.Value as string;
                            break;
                        case "Instructions":
                            instructions = named.Value.Value as string ?? string.Empty;
                            break;
                    }
                }

                ValidateRolePropertyType(prop, roleValue, propLocation, diagnostics);

                if (!string.IsNullOrWhiteSpace(whenProp) && !boolPropertyNames.Contains(whenProp!))
                {
                    diagnostics.Add(new IntentDiagnosticInfo(
                        "VK1303",
                        propLocation.FilePath,
                        propLocation.TextSpan,
                        propLocation.LineSpan,
                        [whenProp!, prop.Name, typeSymbol.Name]));
                }

                generators.Add(new IntentGenerateInfo(
                    PropertyName: prop.Name,
                    PropertyTypeFullName: prop.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    RoleValue: roleValue,
                    WhenPropertyName: string.IsNullOrWhiteSpace(whenProp) ? null : whenProp,
                    Instructions: instructions));
            }
        }

        var accessibility = typeSymbol.DeclaredAccessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Internal => "internal",
            _ => "internal"
        };

        var ns = typeSymbol.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : typeSymbol.ContainingNamespace.ToDisplayString();

        return new IntentContractTargetInfo(
            Namespace: ns,
            TypeName: typeSymbol.Name,
            AccessibilityKeyword: accessibility,
            HasErrors: diagnostics.Count > 0,
            Questions: questions,
            Generators: generators,
            Diagnostics: diagnostics);
    }

    private static void ValidateRolePropertyType(
        IPropertySymbol prop,
        int roleValue,
        (string FilePath, TextSpan TextSpan, LinePositionSpan LineSpan) propLocation,
        List<IntentDiagnosticInfo> diagnostics)
    {
        if (roleValue is RoleReplyGate or RoleRecallGate or RoleToolGate)
        {
            if (prop.Type.SpecialType != SpecialType.System_Boolean)
            {
                diagnostics.Add(new IntentDiagnosticInfo(
                    "VK1302",
                    propLocation.FilePath,
                    propLocation.TextSpan,
                    propLocation.LineSpan,
                    [prop.Name, GetRoleName(roleValue), prop.Type.ToDisplayString(), "bool"]));
            }
        }
        else if (roleValue is RoleQueryCue or RoleRoutingProfile)
        {
            if (prop.Type.SpecialType != SpecialType.System_String)
            {
                diagnostics.Add(new IntentDiagnosticInfo(
                    "VK1302",
                    propLocation.FilePath,
                    propLocation.TextSpan,
                    propLocation.LineSpan,
                    [prop.Name, GetRoleName(roleValue), prop.Type.ToDisplayString(), "string?"]));
            }
        }
    }

    private static void Execute(SourceProductionContext context, IntentContractTargetInfo target)
    {
        foreach (var diag in target.Diagnostics)
        {
            var descriptor = diag.DescriptorId switch
            {
                "VK1301" => VKDiagnosticDescriptors.IntentContractMustBeSealedPartialRecord,
                "VK1302" => VKDiagnosticDescriptors.IntentRolePropertyTypeMismatch,
                "VK1303" => VKDiagnosticDescriptors.IntentGenerateWhenInvalid,
                "VK1304" => VKDiagnosticDescriptors.IntentChoiceMissingAttribute,
                "VK1305" => VKDiagnosticDescriptors.IntentMinConfidenceOutOfRange,
                "VK1306" => VKDiagnosticDescriptors.IntentPropertyConflictingAttributes,
                _ => null
            };

            if (descriptor is null)
            {
                continue;
            }

            var location = string.IsNullOrEmpty(diag.FilePath)
                ? Location.None
                : Location.Create(diag.FilePath, diag.TextSpan, diag.LineSpan);

            context.ReportDiagnostic(Diagnostic.Create(descriptor, location, diag.Args.Cast<object>().ToArray()));
        }

        if (target.HasErrors)
        {
            return;
        }

        var code = EmitPlan(target);
        var hintName = string.IsNullOrEmpty(target.Namespace)
            ? $"{target.TypeName}.IntentPlan.g.cs"
            : $"{target.Namespace}.{target.TypeName}.IntentPlan.g.cs";

        context.AddSource(hintName, code);
    }

    private static string EmitPlan(IntentContractTargetInfo target)
    {
        var sb = SourceCodeBuilder.CreateWithHeader();
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using VK.Blocks.AI.Cortex;");
        sb.AppendLine();
        if (!string.IsNullOrEmpty(target.Namespace))
        {
            sb.AppendLine($"namespace {target.Namespace};");
            sb.AppendLine();
        }

        var typeName = target.TypeName;
        var decisionPromptBlock = BuildDecisionPromptBlock(target.Questions);
        var generatePromptBlock = BuildGeneratePromptBlock(target.Generators);

        sb.AppendLine($"{target.AccessibilityKeyword} sealed partial record {typeName}");
        sb.AppendLine("{");
        sb.AppendLine($"    /// <summary>Gets the compile-time generated reflection-free intent plan for <see cref=\"{typeName}\"/>.</summary>");
        sb.AppendLine($"    public static global::VK.Blocks.AI.Cortex.IVKIntentPlan<{typeName}> Plan {{ get; }} = new GeneratedIntentPlan();");
        sb.AppendLine();
        sb.AppendLine($"    private sealed class GeneratedIntentPlan : global::VK.Blocks.AI.Cortex.IVKIntentPlan<{typeName}>");
        sb.AppendLine("    {");

        // Questions
        sb.AppendLine("        public global::System.Collections.Generic.IReadOnlyList<global::VK.Blocks.AI.Cortex.VKIntentQuestionSpec> Questions { get; } =");
        sb.AppendLine("        [");
        foreach (var q in target.Questions)
        {
            sb.AppendLine("            new global::VK.Blocks.AI.Cortex.VKIntentQuestionSpec");
            sb.AppendLine("            {");
            sb.AppendLine($"                PropertyName = \"{Escape(q.PropertyName)}\",");
            sb.AppendLine($"                Kind = (global::VK.Blocks.AI.Cortex.VKIntentKind){q.KindValue},");
            sb.AppendLine($"                Role = (global::VK.Blocks.AI.Cortex.VKIntentRole){q.RoleValue},");
            sb.AppendLine($"                MinConfidence = {q.MinConfidence.ToString("R", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"                Instructions = \"{Escape(q.Instructions)}\",");
            if (q.Choices.Count == 0)
            {
                sb.AppendLine("                Choices = []");
            }
            else
            {
                sb.AppendLine("                Choices =");
                sb.AppendLine("                [");
                foreach (var c in q.Choices)
                {
                    sb.AppendLine($"                    new global::VK.Blocks.AI.Cortex.VKIntentChoiceSpec {{ Name = \"{Escape(c.Name)}\", Description = \"{Escape(c.Description)}\" }},");
                }
                sb.AppendLine("                ]");
            }
            sb.AppendLine("            },");
        }
        sb.AppendLine("        ];");
        sb.AppendLine();

        // Generators
        sb.AppendLine("        public global::System.Collections.Generic.IReadOnlyList<global::VK.Blocks.AI.Cortex.VKIntentGenerateSpec> Generators { get; } =");
        sb.AppendLine("        [");
        foreach (var g in target.Generators)
        {
            sb.AppendLine("            new global::VK.Blocks.AI.Cortex.VKIntentGenerateSpec");
            sb.AppendLine("            {");
            sb.AppendLine($"                PropertyName = \"{Escape(g.PropertyName)}\",");
            sb.AppendLine($"                Role = (global::VK.Blocks.AI.Cortex.VKIntentRole){g.RoleValue},");
            var whenExpr = g.WhenPropertyName is null ? "null" : $"\"{Escape(g.WhenPropertyName)}\"";
            sb.AppendLine($"                WhenPropertyName = {whenExpr},");
            sb.AppendLine($"                Instructions = \"{Escape(g.Instructions)}\"");
            sb.AppendLine("            },");
        }
        sb.AppendLine("        ];");
        sb.AppendLine();

        sb.AppendLine($"        public string DecisionPromptBlock => \"{Escape(decisionPromptBlock)}\";");
        sb.AppendLine($"        public string GeneratePromptBlock => \"{Escape(generatePromptBlock)}\";");
        sb.AppendLine();

        // Role getters
        EmitBoolRoleGetter(sb, typeName, "GetReplyGate", target.Questions, RoleReplyGate);
        EmitBoolRoleGetter(sb, typeName, "GetRecallGate", target.Questions, RoleRecallGate);
        EmitBoolRoleGetter(sb, typeName, "GetToolGate", target.Questions, RoleToolGate);
        EmitStringRoleGetter(sb, typeName, "GetQueryCue", target.Questions, target.Generators, RoleQueryCue);
        EmitStringRoleGetter(sb, typeName, "GetRoutingProfile", target.Questions, target.Generators, RoleRoutingProfile);

        // ShouldRunGenerator
        sb.AppendLine($"        public bool ShouldRunGenerator(string propertyName, {typeName} current)");
        sb.AppendLine("        {");
        if (target.Generators.Count == 0)
        {
            sb.AppendLine("            return false;");
        }
        else
        {
            sb.AppendLine("            return propertyName switch");
            sb.AppendLine("            {");
            foreach (var g in target.Generators)
            {
                var cond = g.WhenPropertyName is null ? "true" : $"current.{g.WhenPropertyName}";
                sb.AppendLine($"                \"{Escape(g.PropertyName)}\" => {cond},");
            }
            sb.AppendLine("                _ => false");
            sb.AppendLine("            };");
        }
        sb.AppendLine("        }");
        sb.AppendLine();

        // ApplyFieldConfidenceFallback
        sb.AppendLine($"        public {typeName} ApplyFieldConfidenceFallback(");
        sb.AppendLine($"            {typeName} candidate,");
        sb.AppendLine("            global::System.Collections.Generic.IReadOnlyDictionary<string, double> confidences,");
        sb.AppendLine("            out bool anyFallbackApplied)");
        sb.AppendLine("        {");
        sb.AppendLine("            anyFallbackApplied = false;");
        sb.AppendLine($"            var fallback = {typeName}.Default;");
        sb.AppendLine("            var result = candidate;");
        foreach (var q in target.Questions)
        {
            var minConf = q.MinConfidence.ToString("R", CultureInfo.InvariantCulture);
            sb.AppendLine($"            if (confidences.TryGetValue(\"{Escape(q.PropertyName)}\", out var conf_{q.PropertyName}) && conf_{q.PropertyName} < {minConf})");
            sb.AppendLine("            {");
            sb.AppendLine($"                result = result with {{ {q.PropertyName} = fallback.{q.PropertyName} }};");
            sb.AppendLine("                anyFallbackApplied = true;");
            sb.AppendLine("            }");
        }
        sb.AppendLine("            return result;");
        sb.AppendLine("        }");
        sb.AppendLine();

        // ApplyPreResolvedRoles
        sb.AppendLine($"        public {typeName} ApplyPreResolvedRoles(");
        sb.AppendLine($"            {typeName} current,");
        sb.AppendLine("            global::System.Collections.Generic.IReadOnlyDictionary<global::VK.Blocks.AI.Cortex.VKIntentRole, object> preResolvedRoles)");
        sb.AppendLine("        {");
        sb.AppendLine("            var result = current;");
        foreach (var q in target.Questions.Where(static q => q.RoleValue != RoleNone))
        {
            sb.AppendLine($"            if (preResolvedRoles.TryGetValue((global::VK.Blocks.AI.Cortex.VKIntentRole){q.RoleValue}, out var pre_{q.PropertyName}) && pre_{q.PropertyName} is {q.PropertyTypeFullName} typed_{q.PropertyName})");
            sb.AppendLine("            {");
            sb.AppendLine($"                result = result with {{ {q.PropertyName} = typed_{q.PropertyName} }};");
            sb.AppendLine("            }");
        }
        foreach (var g in target.Generators.Where(static g => g.RoleValue != RoleNone))
        {
            sb.AppendLine($"            if (preResolvedRoles.TryGetValue((global::VK.Blocks.AI.Cortex.VKIntentRole){g.RoleValue}, out var preGen_{g.PropertyName}) && preGen_{g.PropertyName} is {g.PropertyTypeFullName} typedGen_{g.PropertyName})");
            sb.AppendLine("            {");
            sb.AppendLine($"                result = result with {{ {g.PropertyName} = typedGen_{g.PropertyName} }};");
            sb.AppendLine("            }");
        }
        sb.AppendLine("            return result;");
        sb.AppendLine("        }");
        sb.AppendLine();

        // MergeGeneratedFields
        sb.AppendLine($"        public {typeName} MergeGeneratedFields(");
        sb.AppendLine($"            {typeName} decisions,");
        sb.AppendLine($"            {typeName} generated,");
        sb.AppendLine("            global::System.Collections.Generic.IReadOnlySet<string> executedGenerators)");
        sb.AppendLine("        {");
        sb.AppendLine("            var result = decisions;");
        foreach (var g in target.Generators)
        {
            sb.AppendLine($"            if (executedGenerators.Contains(\"{Escape(g.PropertyName)}\"))");
            sb.AppendLine("            {");
            sb.AppendLine($"                result = result with {{ {g.PropertyName} = generated.{g.PropertyName} }};");
            sb.AppendLine("            }");
        }
        sb.AppendLine("            return result;");
        sb.AppendLine("        }");
        sb.AppendLine();

        // ApplyDecisionAnswers
        sb.AppendLine($"        public {typeName} ApplyDecisionAnswers(");
        sb.AppendLine($"            {typeName} current,");
        sb.AppendLine("            global::System.Collections.Generic.IReadOnlyDictionary<string, global::VK.Blocks.AI.VKDecisionAnswer> answers,");
        sb.AppendLine("            global::System.Collections.Generic.IDictionary<string, double> confidences)");
        sb.AppendLine("        {");
        sb.AppendLine("            var result = current;");
        foreach (var q in target.Questions)
        {
            var propName = q.PropertyName;
            sb.AppendLine($"            if (answers.TryGetValue(\"{Escape(propName)}\", out var ans_{propName}))");
            sb.AppendLine("            {");
            sb.AppendLine($"                confidences[\"{Escape(propName)}\"] = global::System.Math.Clamp(ans_{propName}.Confidence, 0.0, 1.0);");
            if (q.KindValue == KindYesNo)
            {
                if (q.PropertyTypeFullName is "bool" or "global::System.Boolean" or "System.Boolean")
                {
                    sb.AppendLine($"                if (ans_{propName}.YesNo is {{ }} yesNo_{propName})");
                    sb.AppendLine("                {");
                    sb.AppendLine($"                    result = result with {{ {propName} = yesNo_{propName} }};");
                    sb.AppendLine("                }");
                }
            }
            else if (q.KindValue == KindChoice)
            {
                if (q.PropertyTypeFullName is "string" or "string?" or "global::System.String" or "System.String")
                {
                    sb.AppendLine($"                if (!string.IsNullOrWhiteSpace(ans_{propName}.Choice))");
                    sb.AppendLine("                {");
                    sb.AppendLine($"                    result = result with {{ {propName} = ans_{propName}.Choice }};");
                    sb.AppendLine("                }");
                }
                else
                {
                    sb.AppendLine($"                if (!string.IsNullOrWhiteSpace(ans_{propName}.Choice) && global::System.Enum.TryParse<{q.PropertyTypeFullName}>(ans_{propName}.Choice, ignoreCase: true, out var choice_{propName}))");
                    sb.AppendLine("                {");
                    sb.AppendLine($"                    result = result with {{ {propName} = choice_{propName} }};");
                    sb.AppendLine("                }");
                }
            }
            else if (q.KindValue == KindScore)
            {
                if (q.PropertyTypeFullName is "double" or "global::System.Double" or "System.Double")
                {
                    sb.AppendLine($"                if (ans_{propName}.Score is {{ }} score_{propName})");
                    sb.AppendLine("                {");
                    sb.AppendLine($"                    result = result with {{ {propName} = score_{propName} }};");
                    sb.AppendLine("                }");
                }
                else if (q.PropertyTypeFullName is "float" or "global::System.Single" or "System.Single")
                {
                    sb.AppendLine($"                if (ans_{propName}.Score is {{ }} score_{propName})");
                    sb.AppendLine("                {");
                    sb.AppendLine($"                    result = result with {{ {propName} = (float)score_{propName} }};");
                    sb.AppendLine("                }");
                }
                else if (q.PropertyTypeFullName is "int" or "global::System.Int32" or "System.Int32")
                {
                    sb.AppendLine($"                if (ans_{propName}.Score is {{ }} score_{propName})");
                    sb.AppendLine("                {");
                    sb.AppendLine($"                    result = result with {{ {propName} = (int)global::System.Math.Round(score_{propName}) }};");
                    sb.AppendLine("                }");
                }
                else
                {
                    sb.AppendLine($"                if (ans_{propName}.Score is {{ }} score_{propName})");
                    sb.AppendLine("                {");
                    sb.AppendLine($"                    var enumValues_{propName} = global::System.Enum.GetValues<{q.PropertyTypeFullName}>();");
                    sb.AppendLine($"                    if (enumValues_{propName}.Length > 0)");
                    sb.AppendLine("                    {");
                    sb.AppendLine($"                        var idx_{propName} = global::System.Math.Clamp((int)global::System.Math.Round(score_{propName} * (enumValues_{propName}.Length - 1)), 0, enumValues_{propName}.Length - 1);");
                    sb.AppendLine($"                        result = result with {{ {propName} = enumValues_{propName}[idx_{propName}] }};");
                    sb.AppendLine("                    }");
                    sb.AppendLine("                }");
                }
            }
            sb.AppendLine("            }");
        }
        sb.AppendLine("            return result;");
        sb.AppendLine("        }");

        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static void EmitBoolRoleGetter(
        StringBuilder sb,
        string typeName,
        string methodName,
        IReadOnlyList<IntentQuestionInfo> questions,
        int targetRole)
    {
        var match = questions.FirstOrDefault(q => q.RoleValue == targetRole);
        var body = match is null ? "null" : $"intent.{match.PropertyName}";
        sb.AppendLine($"        public bool? {methodName}({typeName} intent) => {body};");
    }

    private static void EmitStringRoleGetter(
        StringBuilder sb,
        string typeName,
        string methodName,
        IReadOnlyList<IntentQuestionInfo> questions,
        IReadOnlyList<IntentGenerateInfo> generators,
        int targetRole)
    {
        var qMatch = questions.FirstOrDefault(q => q.RoleValue == targetRole);
        var gMatch = generators.FirstOrDefault(g => g.RoleValue == targetRole);
        var body = qMatch is not null
            ? $"intent.{qMatch.PropertyName}"
            : (gMatch is not null ? $"intent.{gMatch.PropertyName}" : "null");
        sb.AppendLine($"        public string? {methodName}({typeName} intent) => {body};");
    }

    private static string BuildDecisionPromptBlock(IReadOnlyList<IntentQuestionInfo> questions)
    {
        if (questions.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("[INTENT DECISION FIELDS]");
        foreach (var q in questions)
        {
            var kindName = q.KindValue switch
            {
                KindYesNo => "YesNo",
                KindChoice => "Choice",
                KindScore => "Score",
                _ => "Unknown"
            };
            sb.Append("- ").Append(q.PropertyName).Append(" (").Append(kindName).Append("): ").AppendLine(q.Instructions);
            if (q.Choices.Count > 0)
            {
                foreach (var c in q.Choices)
                {
                    sb.Append("  * ").Append(c.Name).Append(": ").AppendLine(c.Description);
                }
            }
        }
        return sb.ToString().TrimEnd();
    }

    private static string BuildGeneratePromptBlock(IReadOnlyList<IntentGenerateInfo> generators)
    {
        if (generators.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("[INTENT GENERATIVE FIELDS]");
        foreach (var g in generators)
        {
            sb.Append("- ").Append(g.PropertyName).Append(": ").AppendLine(g.Instructions);
        }
        return sb.ToString().TrimEnd();
    }

    private static AttributeData? FindAttribute(ISymbol symbol, string fullName)
        => symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == fullName);

    private static (string FilePath, TextSpan TextSpan, LinePositionSpan LineSpan) GetLocationParts(Location? location)
    {
        if (location is null || !location.IsInSource)
        {
            return (string.Empty, default, default);
        }

        var mapped = location.GetLineSpan();
        return (mapped.Path, location.SourceSpan, mapped.Span);
    }

    private static string GetRoleName(int roleValue) => roleValue switch
    {
        RoleReplyGate => "ReplyGate",
        RoleRecallGate => "RecallGate",
        RoleToolGate => "ToolGate",
        RoleQueryCue => "QueryCue",
        RoleRoutingProfile => "RoutingProfile",
        _ => "None"
    };

    private static string Escape(string value)
        => value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\r", "")
            .Replace("\n", "\\n");
}
