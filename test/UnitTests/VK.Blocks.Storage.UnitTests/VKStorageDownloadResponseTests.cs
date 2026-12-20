using System;
using System.IO;
using System.Threading.Tasks;
using VK.Blocks.Storage;

namespace VK.Blocks.Storage.UnitTests;

public sealed class VKStorageDownloadResponseTests
{
    [Fact]
    public async Task DisposeAsync_WhenContentIsNotNull_DisposesStream()
    {
        // Arrange
        var testStream = new TestStream();
        var response = new VKStorageDownloadResponse(testStream, "application/pdf", "sample.pdf");

        // Act
        await response.DisposeAsync();

        // Assert
        testStream.IsDisposed.Should().BeTrue();
    }

    private sealed class TestStream : MemoryStream
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }

        public override ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return base.DisposeAsync();
        }
    }
}
