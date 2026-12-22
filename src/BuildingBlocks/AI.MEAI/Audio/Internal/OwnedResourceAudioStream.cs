using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Audio.Internal;

/// <summary>
/// Wraps a live audio <see cref="Stream"/> together with an auxiliary <see cref="IDisposable"/> owner
/// (such as a dynamically created <see cref="Microsoft.Extensions.AI.ITextToSpeechClient"/>) so both
/// are disposed cleanly once the caller finishes reading the stream.
/// </summary>
internal sealed class OwnedResourceAudioStream(Stream innerStream, IDisposable? owner) : Stream
{
    private readonly Stream _innerStream = VKGuard.NotNull(innerStream);
    private readonly IDisposable? _owner = owner;
    private int _disposed;

    public override bool CanRead => _innerStream.CanRead;
    public override bool CanSeek => _innerStream.CanSeek;
    public override bool CanWrite => _innerStream.CanWrite;
    public override long Length => _innerStream.Length;

    public override long Position
    {
        get => _innerStream.Position;
        set => _innerStream.Position = value;
    }

    public override void Flush() => _innerStream.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken)
        => _innerStream.FlushAsync(cancellationToken);

    public override int Read(byte[] buffer, int offset, int count)
        => _innerStream.Read(buffer, offset, count);

    public override int Read(Span<byte> buffer)
        => _innerStream.Read(buffer);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => _innerStream.ReadAsync(buffer, offset, count, cancellationToken);

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => _innerStream.ReadAsync(buffer, cancellationToken);

    public override long Seek(long offset, SeekOrigin origin)
        => _innerStream.Seek(offset, origin);

    public override void SetLength(long value)
        => _innerStream.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count)
        => _innerStream.Write(buffer, offset, count);

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            try
            {
                _innerStream.Dispose();
            }
            finally
            {
                _owner?.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            try
            {
                await _innerStream.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                if (_owner is IAsyncDisposable asyncOwner)
                {
                    await asyncOwner.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    _owner?.Dispose();
                }
            }
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }
}
