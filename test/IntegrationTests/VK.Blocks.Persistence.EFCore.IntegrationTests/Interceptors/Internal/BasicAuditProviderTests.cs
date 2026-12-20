using System;
using FluentAssertions;
using VK.Blocks.Core;
using VK.Blocks.Persistence.EFCore.Interceptors.Internal;
using Xunit;

namespace VK.Blocks.Persistence.EFCore.Tests.Abstractions;

/// <summary>
/// Unit tests for <see cref="BasicAuditProvider"/>.
/// </summary>
public class BasicAuditProviderTests
{
    /// <summary>
    /// Verifies that the constructor correctly initializes the default properties.
    /// </summary>
    [Fact]
    public void Constructor_SetsProperties()
    {
        // Arrange & Act
        var provider = new BasicAuditProvider(TimeProvider.System);

        // Assert
        provider.CurrentUserId.Should().Be(VKUserId.System);
        provider.UtcNow.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(1));
    }
}




