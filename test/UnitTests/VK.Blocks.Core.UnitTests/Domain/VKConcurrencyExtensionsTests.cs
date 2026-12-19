using System;
using FluentAssertions;
using Xunit;

namespace VK.Blocks.Core.UnitTests.Domain;

public sealed class VKConcurrencyExtensionsTests
{
    private sealed class DummyConcurrencyEntity : IVKConcurrency
    {
        public byte[] RowVersion { get; set; } = [];
    }

    [Fact]
    public void ValidateConcurrencyToken_WhenMatchingBase64_ReturnsSuccess()
    {
        // Arrange
        var versionBytes = new byte[] { 1, 2, 3, 4 };
        var entity = new DummyConcurrencyEntity { RowVersion = versionBytes };
        var base64 = Convert.ToBase64String(versionBytes);

        // Act
        var result = entity.ValidateConcurrencyToken(base64);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ValidateConcurrencyToken_WhenMismatchedBase64_ReturnsConflict()
    {
        // Arrange
        var entity = new DummyConcurrencyEntity { RowVersion = [1, 2, 3, 4] };
        var otherBytes = new byte[] { 5, 6, 7, 8 };
        var base64 = Convert.ToBase64String(otherBytes);

        // Act
        var result = entity.ValidateConcurrencyToken(base64);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKCoreErrors.Concurrency.ConcurrentUpdate.Code);
        result.FirstError.Type.Should().Be(VKErrorType.Conflict);
    }

    [Fact]
    public void ValidateConcurrencyToken_WhenNullOrEmptyBase64_ReturnsSuccess()
    {
        // Arrange
        var entity = new DummyConcurrencyEntity { RowVersion = [1, 2, 3, 4] };

        // Act & Assert
        entity.ValidateConcurrencyToken((string?)null).IsSuccess.Should().BeTrue();
        entity.ValidateConcurrencyToken(string.Empty).IsSuccess.Should().BeTrue();
        entity.ValidateConcurrencyToken("   ").IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ValidateConcurrencyToken_WhenInvalidBase64_ReturnsValidation()
    {
        // Arrange
        var entity = new DummyConcurrencyEntity { RowVersion = [1, 2, 3, 4] };

        // Act
        var result = entity.ValidateConcurrencyToken("not-valid-base64!!!");

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKCoreErrors.Concurrency.InvalidTokenFormat.Code);
        result.FirstError.Type.Should().Be(VKErrorType.Validation);
    }

    [Fact]
    public void ValidateConcurrencyToken_WhenMatchingBytes_ReturnsSuccess()
    {
        // Arrange
        var bytes = new byte[] { 10, 20, 30 };
        var entity = new DummyConcurrencyEntity { RowVersion = bytes };

        // Act
        var result = entity.ValidateConcurrencyToken(new byte[] { 10, 20, 30 });

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ValidateConcurrencyToken_WhenMismatchedBytes_ReturnsConflict()
    {
        // Arrange
        var entity = new DummyConcurrencyEntity { RowVersion = [10, 20, 30] };

        // Act
        var result = entity.ValidateConcurrencyToken(new byte[] { 99, 99, 99 });

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKCoreErrors.Concurrency.ConcurrentUpdate.Code);
    }

    [Fact]
    public void ToRowVersionBase64_WhenHasBytes_ReturnsBase64String()
    {
        // Arrange
        var bytes = new byte[] { 1, 2, 3 };
        var entity = new DummyConcurrencyEntity { RowVersion = bytes };

        // Act
        var base64 = entity.ToRowVersionBase64();

        // Assert
        base64.Should().Be(Convert.ToBase64String(bytes));
    }

    [Fact]
    public void ToRowVersionBase64_WhenNullOrEmpty_ReturnsNull()
    {
        // Arrange
        DummyConcurrencyEntity? nullEntity = null;
        var emptyEntity = new DummyConcurrencyEntity { RowVersion = [] };

        // Act & Assert
        nullEntity.ToRowVersionBase64().Should().BeNull();
        emptyEntity.ToRowVersionBase64().Should().BeNull();
    }
}
