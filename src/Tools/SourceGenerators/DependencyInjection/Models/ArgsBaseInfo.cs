using VK.Tools.SourceGenerators.Utilities;

namespace VK.Tools.SourceGenerators.DependencyInjection.Models;

internal sealed record ArgsBaseInfo(
    string TypeName,
    string FullNamespace,
    EquatableArray<PropertyTarget> Properties
);
