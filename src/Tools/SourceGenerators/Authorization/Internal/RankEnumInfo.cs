using VK.Tools.SourceGenerators.Utilities;

namespace VK.Tools.SourceGenerators.Authorization.Internal;

/// <summary>
/// Intermediate model for rank enum information used during the generation process.
/// </summary>
/// <param name="Namespace">The namespace of the enum.</param>
/// <param name="Name">The name of the enum.</param>
/// <param name="Members">The list of enum members.</param>
internal sealed record RankEnumInfo(string Namespace, string Name, EquatableArray<string> Members);
