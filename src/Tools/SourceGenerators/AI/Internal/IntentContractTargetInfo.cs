using VK.Tools.SourceGenerators.Utilities;
using Microsoft.CodeAnalysis.Text;

namespace VK.Tools.SourceGenerators.AI.Internal;

internal sealed record IntentDiagnosticInfo(
    string DescriptorId,
    string FilePath,
    TextSpan TextSpan,
    LinePositionSpan LineSpan,
    EquatableArray<string> Args);

internal sealed record IntentChoiceOptionInfo(
    string Name,
    string Description);

internal sealed record IntentQuestionInfo(
    string PropertyName,
    string PropertyTypeFullName,
    int KindValue,
    int RoleValue,
    double MinConfidence,
    string Instructions,
    EquatableArray<IntentChoiceOptionInfo> Choices);

internal sealed record IntentGenerateInfo(
    string PropertyName,
    string PropertyTypeFullName,
    int RoleValue,
    string? WhenPropertyName,
    string Instructions);

internal sealed record IntentContractTargetInfo(
    string Namespace,
    string TypeName,
    string AccessibilityKeyword,
    bool HasErrors,
    EquatableArray<IntentQuestionInfo> Questions,
    EquatableArray<IntentGenerateInfo> Generators,
    EquatableArray<IntentDiagnosticInfo> Diagnostics);
