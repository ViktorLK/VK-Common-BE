using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.Storage;
using VK.Blocks.Storage.Testing;
using Xunit;

namespace VK.Blocks.Storage.UnitTests;

public sealed class VKInMemoryStorageServiceTests
{
    private readonly VKInMemoryStorageService _storageService;

    public VKInMemoryStorageServiceTests()
    {
        var options = new VKStorageOptions
        {
            EnableSoftDelete = true,
            EnableVersioning = true,
            AllowedExtensions = [".txt", ".png", ".pdf", ".json"]
        };
        _storageService = new VKInMemoryStorageService(options);
    }

    [Fact]
    public async Task UploadAndDownload_WhenValidRequest_SucceedsWithExactContent()
    {
        // Arrange
        var contentString = "Hello VK.Blocks In-Memory Storage!";
        var contentBytes = Encoding.UTF8.GetBytes(contentString);
        var request = new VKStorageUploadRequest(
            "docs/hello.txt",
            "text/plain",
            new MemoryStream(contentBytes),
            new Dictionary<string, string> { ["Author"] = "Viktor" },
            new Dictionary<string, string> { ["Env"] = "Test" });

        // Act
        var uploadResult = await _storageService.Files.UploadAsync(request);
        var existsResult = await _storageService.Files.ExistsAsync("docs/hello.txt");
        var downloadResult = await _storageService.Files.DownloadAsync("docs/hello.txt");

        // Assert
        uploadResult.IsSuccess.Should().BeTrue();
        existsResult.IsSuccess.Should().BeTrue();
        existsResult.Value.Should().BeTrue();

        downloadResult.IsSuccess.Should().BeTrue();
        downloadResult.Value.Should().NotBeNull();
        downloadResult.Value.ContentType.Should().Be("text/plain");

        using var reader = new StreamReader(downloadResult.Value.Content);
        var downloadedText = await reader.ReadToEndAsync();
        downloadedText.Should().Be(contentString);
    }

    [Fact]
    public async Task DownloadRange_WhenSliceRequested_ReturnsPartialContent()
    {
        // Arrange
        var content = "0123456789ABCDEF";
        var bytes = Encoding.UTF8.GetBytes(content);
        await _storageService.Files.UploadAsync(new VKStorageUploadRequest("range.txt", "text/plain", new MemoryStream(bytes)));

        // Act
        var rangeResult = await _storageService.Files.DownloadRangeAsync("range.txt", VKStorageRange.Slice(5, 5));

        // Assert
        rangeResult.IsSuccess.Should().BeTrue();
        using var reader = new StreamReader(rangeResult.Value.Content);
        var text = await reader.ReadToEndAsync();
        text.Should().Be("56789");
    }

    [Fact]
    public async Task CopyMoveRename_ShouldPerformServerSideOperations()
    {
        // Arrange
        var bytes = Encoding.UTF8.GetBytes("Data to copy and move");
        await _storageService.Files.UploadAsync(new VKStorageUploadRequest("original.txt", "text/plain", new MemoryStream(bytes)));

        // Act 1: Copy
        var copyResult = await _storageService.Files.CopyAsync("original.txt", "copied.txt");
        copyResult.IsSuccess.Should().BeTrue();
        (await _storageService.Files.ExistsAsync("copied.txt")).Value.Should().BeTrue();
        (await _storageService.Files.ExistsAsync("original.txt")).Value.Should().BeTrue();

        // Act 2: Move
        var moveResult = await _storageService.Files.MoveAsync("copied.txt", "moved.txt");
        moveResult.IsSuccess.Should().BeTrue();
        (await _storageService.Files.ExistsAsync("copied.txt")).Value.Should().BeFalse();
        (await _storageService.Files.ExistsAsync("moved.txt")).Value.Should().BeTrue();

        // Act 3: Rename
        var renameResult = await _storageService.Files.RenameAsync("moved.txt", "renamed.txt");
        renameResult.IsSuccess.Should().BeTrue();
        (await _storageService.Files.ExistsAsync("moved.txt")).Value.Should().BeFalse();
        (await _storageService.Files.ExistsAsync("renamed.txt")).Value.Should().BeTrue();
    }

    [Fact]
    public async Task SoftDeleteAndUndelete_WhenEnabled_RestoresDeletedItem()
    {
        // Arrange
        var bytes = Encoding.UTF8.GetBytes("Temporary content");
        await _storageService.Files.UploadAsync(new VKStorageUploadRequest("temp.txt", "text/plain", new MemoryStream(bytes)));

        // Act 1: Soft Delete
        var deleteResult = await _storageService.Files.DeleteAsync("temp.txt", new VKStorageRemoveOptions(VKStorageDeleteMode.SoftDelete));
        deleteResult.IsSuccess.Should().BeTrue();
        (await _storageService.Files.ExistsAsync("temp.txt")).Value.Should().BeFalse();

        // Act 2: Undelete
        var undeleteResult = await _storageService.Files.UndeleteAsync("temp.txt");
        undeleteResult.IsSuccess.Should().BeTrue();
        (await _storageService.Files.ExistsAsync("temp.txt")).Value.Should().BeTrue();
    }

    [Fact]
    public async Task ConditionalWrite_WhenIfMatchMismatch_ReturnsPreconditionFailed()
    {
        // Arrange
        var bytes = Encoding.UTF8.GetBytes("Initial value");
        await _storageService.Files.UploadAsync(new VKStorageUploadRequest("concurrency.txt", "text/plain", new MemoryStream(bytes)));

        // Act
        var badConditionReq = new VKStorageUploadRequest(
            "concurrency.txt",
            "text/plain",
            new MemoryStream(Encoding.UTF8.GetBytes("New value")),
            Condition: VKStorageCondition.MatchETag("\"wrong-etag\""),
            Overwrite: true);

        var result = await _storageService.Files.UploadAsync(badConditionReq);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be(VKStorageErrors.PreconditionFailed.Code);
    }

    [Fact]
    public async Task Leases_WhenAcquired_PreventsDoubleAcquisition()
    {
        // Act 1: Acquire
        var lease1 = await _storageService.Leases.AcquireLeaseAsync("resource.lock", TimeSpan.FromMinutes(1));
        lease1.IsSuccess.Should().BeTrue();

        // Act 2: Try Acquire again
        var lease2 = await _storageService.Leases.AcquireLeaseAsync("resource.lock", TimeSpan.FromMinutes(1));
        lease2.IsFailure.Should().BeTrue();
        lease2.FirstError.Code.Should().Be(VKStorageErrors.LeaseAlreadyHeld.Code);

        // Act 3: Release
        var release = await _storageService.Leases.ReleaseLeaseAsync("resource.lock", lease1.Value.LeaseId);
        release.IsSuccess.Should().BeTrue();

        // Act 4: Re-acquire succeeds
        var lease3 = await _storageService.Leases.AcquireLeaseAsync("resource.lock", TimeSpan.FromMinutes(1));
        lease3.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task BatchOperations_ShouldDeleteAndFetchMetadata()
    {
        // Arrange
        await _storageService.Files.UploadAsync(new VKStorageUploadRequest("batch1.txt", "text/plain", new MemoryStream(Encoding.UTF8.GetBytes("1"))));
        await _storageService.Files.UploadAsync(new VKStorageUploadRequest("batch2.txt", "text/plain", new MemoryStream(Encoding.UTF8.GetBytes("2"))));

        // Act: Batch Get Metadata
        var metaResult = await _storageService.Files.BatchGetMetadataAsync(["batch1.txt", "batch2.txt"]);
        metaResult.IsSuccess.Should().BeTrue();
        metaResult.Value.Should().HaveCount(2);

        // Act: Batch Delete
        var delResult = await _storageService.Files.BatchDeleteAsync(["batch1.txt", "batch2.txt"]);
        delResult.IsSuccess.Should().BeTrue();
        delResult.Value.AllSucceeded.Should().BeTrue();
        (await _storageService.Files.ExistsAsync("batch1.txt")).Value.Should().BeFalse();
        (await _storageService.Files.ExistsAsync("batch2.txt")).Value.Should().BeFalse();
    }
}
