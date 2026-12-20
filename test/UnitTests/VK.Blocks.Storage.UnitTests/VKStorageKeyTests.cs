using System;
using FluentAssertions;
using VK.Blocks.Storage;
using Xunit;

namespace VK.Blocks.Storage.UnitTests;

public sealed class VKStorageKeyTests
{
    [Fact]
    public void Constructor_WhenValidPath_NormalizesAndCreatesKey()
    {
        // Act
        var key = new VKStorageKey("documents\\2026\\report.pdf");

        // Assert
        key.Value.Should().Be("documents/2026/report.pdf");
        key.GetFileName().Should().Be("report.pdf");
        key.GetExtension().Should().Be(".pdf");
        key.GetParentDirectory().Should().Be("documents/2026");
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("folder/../file.txt")]
    [InlineData("folder/./file.txt")]
    [InlineData("invalid|char.txt")]
    [InlineData(".hidden")]
    public void Constructor_WhenInvalidPath_ThrowsArgumentException(string invalidPath)
    {
        // Act
        Action act = () => _ = new VKStorageKey(invalidPath);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Combine_CombinesPrefixAndSubKeyCorrectly()
    {
        // Arrange
        var root = new VKStorageKey("tenants/tenant-100");

        // Act
        var subKey = root.Combine("uploads/avatar.png");

        // Assert
        subKey.Value.Should().Be("tenants/tenant-100/uploads/avatar.png");
    }

    [Fact]
    public void TenantStorageScope_FormatsTenantKeyCorrectly()
    {
        // Act
        var key = VKTenantStorageScope.FormatPath("tenant-001", "invoices/2026-08.pdf");

        // Assert
        key.Value.Should().Be("tenants/tenant-001/invoices/2026-08.pdf");
    }

    [Fact]
    public void UserStorageScope_FormatsUserKeyCorrectly()
    {
        // Act
        var key = VKUserStorageScope.FormatPath("user-456", "profile.jpg");

        // Assert
        key.Value.Should().Be("users/user-456/profile.jpg");
    }
}
