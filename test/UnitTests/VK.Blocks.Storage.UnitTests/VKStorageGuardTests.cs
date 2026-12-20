using System;
using System.Collections.Generic;
using System.IO;
using VK.Blocks.Core;
using VK.Blocks.Storage;

namespace VK.Blocks.Storage.UnitTests;

public sealed class VKStorageGuardTests
{
    private readonly VKStorageOptions _defaultOptions = new()
    {
        MaxFileSizeBytes = 1024 * 1024, // 1MB
        AllowedExtensions = [".jpg", ".png", ".pdf"]
    };

    [Fact]
    public void ValidateSafePath_WhenPathIsValid_ReturnsSuccess()
    {
        // Arrange
        var path = "documents/reports/sample.pdf";

        // Act
        var result = VKStorageGuard.ValidateSafePath(path);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateSafePath_WhenPathIsNullOrWhiteSpace_ReturnsInvalidPathError(string? path)
    {
        // Act
        var result = VKStorageGuard.ValidateSafePath(path);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKStorageErrors.InvalidPath.Code);
    }

    [Theory]
    [InlineData("folder/../file.txt")]
    [InlineData("./file.txt")]
    [InlineData(".\\file.txt")]
    public void ValidateSafePath_WhenPathContainsTraversal_ReturnsValidationFailure(string path)
    {
        // Act
        var result = VKStorageGuard.ValidateSafePath(path);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKStorageErrors.InvalidPath.Code);
    }

    [Theory]
    [InlineData("folder/file*name.txt")]
    [InlineData("folder/file:name.txt")]
    [InlineData("folder/file?name.txt")]
    [InlineData("folder/file<name.txt")]
    [InlineData("folder/file>name.txt")]
    [InlineData("folder/file|name.txt")]
    public void ValidateSafePath_WhenPathContainsIllegalChars_ReturnsValidationFailure(string path)
    {
        // Act
        var result = VKStorageGuard.ValidateSafePath(path);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKStorageErrors.InvalidPath.Code);
    }

    [Theory]
    [InlineData(".hiddenfile")]
    [InlineData("folder/.")]
    [InlineData("folder/trailing ")]
    public void ValidateSafePath_WhenPathStartsOrEndsWithDotOrSpace_ReturnsValidationFailure(string path)
    {
        // Act
        var result = VKStorageGuard.ValidateSafePath(path);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKStorageErrors.InvalidPath.Code);
    }

    [Fact]
    public void ValidateUpload_WhenRequestIsValid_ReturnsSuccess()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var request = new VKStorageUploadRequest("avatar.png", "image/png", stream);

        // Act
        var result = VKStorageGuard.ValidateUpload(request, _defaultOptions);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ValidateUpload_WhenFileNameIsDirectoryMarker_ReturnsInvalidFileName()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var request = new VKStorageUploadRequest($"subfolder/{VKStorageConstants.DirectoryMarker}", "application/octet-stream", stream);

        // Act
        var result = VKStorageGuard.ValidateUpload(request, _defaultOptions);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKStorageErrors.InvalidFileName.Code);
    }

    [Fact]
    public void ValidateUpload_WhenContentLengthExceedsLimit_ReturnsFileSizeExceeded()
    {
        // Arrange
        var options = new VKStorageOptions { MaxFileSizeBytes = 10, AllowedExtensions = [".png"] };
        using var stream = new MemoryStream(new byte[20]);
        var request = new VKStorageUploadRequest("avatar.png", "image/png", stream);

        // Act
        var result = VKStorageGuard.ValidateUpload(request, options);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKStorageErrors.FileSizeExceeded.Code);
    }

    [Fact]
    public void ValidateUpload_WhenExtensionNotAllowed_ReturnsInvalidFileType()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var request = new VKStorageUploadRequest("script.exe", "application/octet-stream", stream);

        // Act
        var result = VKStorageGuard.ValidateUpload(request, _defaultOptions);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKStorageErrors.InvalidFileType.Code);
    }

    [Fact]
    public void EnsureValidUpload_WhenValid_DoesNotThrow()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var request = new VKStorageUploadRequest("avatar.png", "image/png", stream);

        // Act & Assert
        var action = () => VKStorageGuard.EnsureValidUpload(request, _defaultOptions);
        action.Should().NotThrow();
    }

    [Fact]
    public void EnsureValidUpload_WhenInvalidExtension_ThrowsVKStorageValidationException()
    {
        // Arrange
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var request = new VKStorageUploadRequest("malware.exe", "application/octet-stream", stream);

        // Act & Assert
        var action = () => VKStorageGuard.EnsureValidUpload(request, _defaultOptions);
        action.Should().Throw<VKStorageValidationException>()
            .Where(e => e.Code == VKStorageErrors.InvalidFileType.Code);
    }

    [Fact]
    public void EnsureValidDirectory_WhenValid_DoesNotThrow()
    {
        // Act & Assert
        var action = () => VKStorageGuard.EnsureValidDirectory("users/123/documents");
        action.Should().NotThrow();
    }

    [Fact]
    public void EnsureValidDirectory_WhenInvalid_ThrowsVKStorageValidationException()
    {
        // Act & Assert
        var action = () => VKStorageGuard.EnsureValidDirectory("users/../etc");
        action.Should().Throw<VKStorageValidationException>()
            .Where(e => e.Code == VKStorageErrors.InvalidPath.Code);
    }
}
