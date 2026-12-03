using System;
using System.Diagnostics.CodeAnalysis;

namespace VK.Blocks.Core.Guids.Internal;

/// <summary>
/// A default implementation of <see cref="IVKGuidGenerator"/> using <see cref="Guid.NewGuid()"/>.
/// </summary>
internal sealed class DefaultGuidGenerator : IVKGuidGenerator
{
    /// <inheritdoc />
    [SuppressMessage("VK.Determinism", "VK0003", Justification = "Default IVKGuidGenerator implementation wraps Guid.NewGuid().")] // [CS.06]
    public Guid Create() => Guid.NewGuid();
}
