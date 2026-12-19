using VK.Blocks.Core;

namespace VK.Blocks.MultiTenancy.Authorization;

/// <summary>
/// Configuration options for the MultiTenancy.Authorization module.
/// </summary>
[VKOptions]
public sealed partial record VKMultiTenancyAuthorizationOptions : IVKBlockOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether strict mode is enabled.
    /// When set to <c>true</c>, access is denied if tenant information cannot be verified.
    /// Default is <c>true</c>.
    /// </summary>
    public bool StrictMode { get; init; } = true;
}
