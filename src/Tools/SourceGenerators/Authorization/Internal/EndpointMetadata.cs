using VK.Tools.SourceGenerators.Utilities;

namespace VK.Tools.SourceGenerators.Authorization.Internal;

/// <summary>
/// Intermediate model for endpoint authorization metadata used during the generation process.
/// </summary>
internal sealed record EndpointMetadata(
    string EndpointName,
    EquatableArray<string> Permissions,
    EquatableArray<string> Roles,
    string? MinimumRank,
    bool RequiresInternalNetwork,
    bool RequiresWorkingHours);
