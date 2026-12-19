using System;
using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.AI;

namespace VK.Tools.SourceGenerators.UnitTests.AI;

public sealed class VKIntentContractGeneratorTests
{
    private const string ContractStubs = """
using System;
using System.Collections.Generic;

namespace VK.Blocks.AI
{
    public sealed class VKDecisionAnswer
    {
        public bool? YesNo { get; init; }
        public string? Choice { get; init; }
        public double? Score { get; init; }
        public double Confidence { get; init; }
    }
}

namespace VK.Blocks.AI.Cortex
{
    public enum VKIntentKind
    {
        YesNo = 0,
        Choice = 1,
        Score = 2
    }

    public enum VKIntentRole
    {
        None = 0,
        ReplyGate = 1,
        RecallGate = 2,
        ToolGate = 3,
        QueryCue = 4,
        RoutingProfile = 5
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public sealed class VKIntentContractAttribute : Attribute;

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKIntentQuestionAttribute(VKIntentKind kind) : Attribute
    {
        public VKIntentKind Kind { get; } = kind;
        public VKIntentRole Role { get; set; } = VKIntentRole.None;
        public double MinConfidence { get; set; } = 0.5;
        public string Instructions { get; set; } = string.Empty;
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class VKIntentChoiceAttribute(string description) : Attribute
    {
        public string Description { get; } = description;
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKIntentGenerateAttribute : Attribute
    {
        public VKIntentRole Role { get; set; } = VKIntentRole.None;
        public string? When { get; set; }
        public string Instructions { get; set; } = string.Empty;
    }

    public sealed class VKIntentChoiceSpec
    {
        public required string Name { get; init; }
        public required string Description { get; init; }
    }

    public sealed class VKIntentQuestionSpec
    {
        public required string PropertyName { get; init; }
        public required VKIntentKind Kind { get; init; }
        public required VKIntentRole Role { get; init; }
        public required double MinConfidence { get; init; }
        public required string Instructions { get; init; }
        public required IReadOnlyList<VKIntentChoiceSpec> Choices { get; init; }
    }

    public sealed class VKIntentGenerateSpec
    {
        public required string PropertyName { get; init; }
        public required VKIntentRole Role { get; init; }
        public string? WhenPropertyName { get; init; }
        public required string Instructions { get; init; }
    }

    public interface IVKIntentPlan<TIntent> where TIntent : class
    {
        IReadOnlyList<VKIntentQuestionSpec> Questions { get; }
        IReadOnlyList<VKIntentGenerateSpec> Generators { get; }
        string DecisionPromptBlock { get; }
        string GeneratePromptBlock { get; }
        bool? GetReplyGate(TIntent intent);
        bool? GetRecallGate(TIntent intent);
        bool? GetToolGate(TIntent intent);
        string? GetQueryCue(TIntent intent);
        string? GetRoutingProfile(TIntent intent);
        bool ShouldRunGenerator(string propertyName, TIntent current);
        TIntent ApplyFieldConfidenceFallback(TIntent candidate, IReadOnlyDictionary<string, double> confidences, out bool anyFallbackApplied);
        TIntent ApplyPreResolvedRoles(TIntent current, IReadOnlyDictionary<VKIntentRole, object> preResolvedRoles);
        TIntent MergeGeneratedFields(TIntent decisions, TIntent generated, IReadOnlySet<string> executedGenerators);
        TIntent ApplyDecisionAnswers(TIntent current, IReadOnlyDictionary<string, global::VK.Blocks.AI.VKDecisionAnswer> answers, IDictionary<string, double> confidences);
    }

    public interface IVKIntentContract<TSelf> where TSelf : class, IVKIntentContract<TSelf>
    {
        static abstract TSelf Default { get; }
        static abstract IVKIntentPlan<TSelf> Plan { get; }
    }
}
""";

    [Fact]
    public void Generate_WhenValidContractWithYesNoChoiceScoreAndMultipleGenerators_EmitsCompilablePlan()
    {
        const string source = ContractStubs + """

namespace Sample.Host
{
    using VK.Blocks.AI.Cortex;

    public enum SampleTopic : byte
    {
        [VKIntentChoice("General chat.")]
        General = 0,
        [VKIntentChoice("Billing inquiry.")]
        Billing = 1
    }

    public enum SampleUrgency : byte
    {
        [VKIntentChoice("Low.")]
        Low = 0,
        [VKIntentChoice("High.")]
        High = 1
    }

    [VKIntentContract]
    public sealed partial record SampleIntent : IVKIntentContract<SampleIntent>
    {
        [VKIntentQuestion(VKIntentKind.YesNo, Role = VKIntentRole.ReplyGate, MinConfidence = 0.8, Instructions = "Reply?")]
        public bool ShouldReply { get; init; } = true;

        [VKIntentQuestion(VKIntentKind.YesNo, Role = VKIntentRole.RecallGate, MinConfidence = 0.7, Instructions = "Recall?")]
        public bool NeedsRecall { get; init; }

        [VKIntentQuestion(VKIntentKind.YesNo, Role = VKIntentRole.ToolGate, MinConfidence = 0.7, Instructions = "Tool?")]
        public bool NeedsTool { get; init; }

        [VKIntentQuestion(VKIntentKind.Choice, MinConfidence = 0.75, Instructions = "Topic?")]
        public SampleTopic Topic { get; init; } = SampleTopic.General;

        [VKIntentQuestion(VKIntentKind.Score, MinConfidence = 0.6, Instructions = "Urgency?")]
        public SampleUrgency Urgency { get; init; } = SampleUrgency.Low;

        [VKIntentGenerate(Role = VKIntentRole.QueryCue, When = nameof(NeedsRecall), Instructions = "Rewrite query.")]
        public string? QueryCue { get; init; }

        [VKIntentGenerate(Role = VKIntentRole.RoutingProfile, Instructions = "Pick profile.")]
        public string? RoutingProfile { get; init; }

        public static SampleIntent Default { get; } = new();
    }
}
""";

        var (runResult, outputCompilation) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKIntentContractGenerator());

        runResult.Diagnostics.Should().BeEmpty();
        runResult.GeneratedTrees.Should().HaveCount(1);

        var compileErrors = outputCompilation.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        compileErrors.Should().BeEmpty();

        var generatedText = runResult.GeneratedTrees[0].GetText().ToString();
        generatedText.Should().Contain("ignoreCase: true");
        generatedText.Should().Contain("Math.Round");
        generatedText.Should().Contain("ApplyFieldConfidenceFallback");
        generatedText.Should().Contain("ApplyPreResolvedRoles");
        generatedText.Should().Contain("MergeGeneratedFields");
        generatedText.Should().Contain("ShouldRunGenerator");
    }

    [Fact]
    public void Generate_WhenInternalContractInGlobalNamespace_PreservesInternalAccessibilityAndCompiles()
    {
        const string source = ContractStubs + """

[global::VK.Blocks.AI.Cortex.VKIntentContract]
internal sealed partial record GlobalIntent : global::VK.Blocks.AI.Cortex.IVKIntentContract<GlobalIntent>
{
    [global::VK.Blocks.AI.Cortex.VKIntentQuestion(global::VK.Blocks.AI.Cortex.VKIntentKind.YesNo, Role = global::VK.Blocks.AI.Cortex.VKIntentRole.ReplyGate, Instructions = "Reply?")]
    public bool ShouldReply { get; init; } = true;

    public static GlobalIntent Default { get; } = new();
}
""";

        var (runResult, outputCompilation) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKIntentContractGenerator());

        runResult.Diagnostics.Should().BeEmpty();
        runResult.GeneratedTrees.Should().HaveCount(1);

        var compileErrors = outputCompilation.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        compileErrors.Should().BeEmpty();

        var generatedText = runResult.GeneratedTrees[0].GetText().ToString();
        generatedText.Should().Contain("internal sealed partial record GlobalIntent");
        generatedText.Should().NotContain("namespace ;");
    }

    [Theory]
    [InlineData("public partial record BadIntent : IVKIntentContract<BadIntent> { public static BadIntent Default { get; } = new(); }")]
    [InlineData("public sealed record BadIntent : IVKIntentContract<BadIntent> { public static BadIntent Default { get; } = new(); }")]
    [InlineData("public sealed partial class BadIntent : IVKIntentContract<BadIntent> { public static BadIntent Default { get; } = new(); }")]
    [InlineData("public sealed partial record BadIntent { public static BadIntent Default { get; } = new(); }")]
    public void Generate_WhenContractShapeViolatesRequirement_ReportsVK1301AndEmitsNothing(string declaration)
    {
        var source = ContractStubs + $$"""

namespace Sample.Host
{
    using VK.Blocks.AI.Cortex;

    [VKIntentContract]
    {{declaration}}
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKIntentContractGenerator());

        runResult.GeneratedTrees.Should().BeEmpty();
        runResult.Diagnostics.Should().ContainSingle(static d => d.Id == "VK1301" && d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("VKIntentRole.ReplyGate", "string", "\"yes\"")]
    [InlineData("VKIntentRole.RecallGate", "int", "1")]
    [InlineData("VKIntentRole.ToolGate", "string", "\"no\"")]
    [InlineData("VKIntentRole.QueryCue", "bool", "false")]
    [InlineData("VKIntentRole.RoutingProfile", "int", "0")]
    public void Generate_WhenRolePropertyTypeMismatches_ReportsVK1302AndEmitsNothing(
        string roleExpression,
        string propertyType,
        string defaultValue)
    {
        var isQueryOrProfile = roleExpression is "VKIntentRole.QueryCue" or "VKIntentRole.RoutingProfile";
        var attr = isQueryOrProfile
            ? $"[VKIntentGenerate(Role = {roleExpression}, Instructions = \"Test\")]"
            : $"[VKIntentQuestion(VKIntentKind.YesNo, Role = {roleExpression}, Instructions = \"Test\")]";

        var source = ContractStubs + $$"""

namespace Sample.Host
{
    using VK.Blocks.AI.Cortex;

    [VKIntentContract]
    public sealed partial record BadRoleIntent : IVKIntentContract<BadRoleIntent>
    {
        {{attr}}
        public {{propertyType}} TargetProp { get; init; } = {{defaultValue}};

        public static BadRoleIntent Default { get; } = new();
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKIntentContractGenerator());

        runResult.GeneratedTrees.Should().BeEmpty();
        runResult.Diagnostics.Should().ContainSingle(static d => d.Id == "VK1302" && d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("\"DoesNotExist\"")]
    [InlineData("nameof(Topic)")]
    public void Generate_WhenGenerateWhenIsInvalid_ReportsVK1303AndEmitsNothing(string whenExpression)
    {
        var source = ContractStubs + $$"""

namespace Sample.Host
{
    using VK.Blocks.AI.Cortex;

    [VKIntentContract]
    public sealed partial record BadWhenIntent : IVKIntentContract<BadWhenIntent>
    {
        public string Topic { get; init; } = "general";

        [VKIntentGenerate(Role = VKIntentRole.QueryCue, When = {{whenExpression}}, Instructions = "Cue")]
        public string? QueryCue { get; init; }

        public static BadWhenIntent Default { get; } = new();
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKIntentContractGenerator());

        runResult.GeneratedTrees.Should().BeEmpty();
        runResult.Diagnostics.Should().ContainSingle(static d => d.Id == "VK1303" && d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("VKIntentKind.Choice", "string", "\"a\"")]
    [InlineData("VKIntentKind.Score", "double", "0.5")]
    [InlineData("VKIntentKind.Choice", "MissingChoiceAttrEnum", "MissingChoiceAttrEnum.A")]
    [InlineData("VKIntentKind.Score", "BlankChoiceAttrEnum", "BlankChoiceAttrEnum.A")]
    public void Generate_WhenChoiceOrScoreEnumOrAttributeInvalid_ReportsVK1304AndEmitsNothing(
        string kindExpression,
        string propertyType,
        string defaultValue)
    {
        var source = ContractStubs + $$"""

namespace Sample.Host
{
    using VK.Blocks.AI.Cortex;

    public enum MissingChoiceAttrEnum : byte
    {
        [VKIntentChoice("Valid.")]
        A = 0,
        B = 1
    }

    public enum BlankChoiceAttrEnum : byte
    {
        [VKIntentChoice("   ")]
        A = 0
    }

    [VKIntentContract]
    public sealed partial record BadChoiceIntent : IVKIntentContract<BadChoiceIntent>
    {
        [VKIntentQuestion({{kindExpression}}, Instructions = "Select")]
        public {{propertyType}} Value { get; init; } = {{defaultValue}};

        public static BadChoiceIntent Default { get; } = new();
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKIntentContractGenerator());

        runResult.GeneratedTrees.Should().BeEmpty();
        runResult.Diagnostics.Should().ContainSingle(static d => d.Id == "VK1304" && d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1.01")]
    [InlineData("double.NaN")]
    public void Generate_WhenMinConfidenceOutOfRange_ReportsVK1305AndEmitsNothing(string minConfidenceExpr)
    {
        var source = ContractStubs + $$"""

namespace Sample.Host
{
    using VK.Blocks.AI.Cortex;

    [VKIntentContract]
    public sealed partial record BadConfidenceIntent : IVKIntentContract<BadConfidenceIntent>
    {
        [VKIntentQuestion(VKIntentKind.YesNo, MinConfidence = {{minConfidenceExpr}}, Instructions = "Reply?")]
        public bool ShouldReply { get; init; } = true;

        public static BadConfidenceIntent Default { get; } = new();
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKIntentContractGenerator());

        runResult.GeneratedTrees.Should().BeEmpty();
        runResult.Diagnostics.Should().ContainSingle(static d => d.Id == "VK1305" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Generate_WhenPropertyHasBothQuestionAndGenerateAttributes_ReportsVK1306AndEmitsNothing()
    {
        const string source = ContractStubs + """

namespace Sample.Host
{
    using VK.Blocks.AI.Cortex;

    [VKIntentContract]
    public sealed partial record ConflictingIntent : IVKIntentContract<ConflictingIntent>
    {
        [VKIntentQuestion(VKIntentKind.YesNo, Instructions = "Q")]
        [VKIntentGenerate(Instructions = "G")]
        public bool Ambiguous { get; init; }

        public static ConflictingIntent Default { get; } = new();
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new VKIntentContractGenerator());

        runResult.GeneratedTrees.Should().BeEmpty();
        runResult.Diagnostics.Should().ContainSingle(static d => d.Id == "VK1306" && d.Severity == DiagnosticSeverity.Error);
    }
}
