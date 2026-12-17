using System.Threading.Channels;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Capture.Internal;

internal readonly record struct VestigeAuditEnvelope(VKAIAuditRecord Record, VKAIAuditPayload? Payload);

internal sealed class VestigeAuditChannel
{
    private readonly Channel<VestigeAuditEnvelope> _channel;

    public VestigeAuditChannel(VKAICaptureOptions options)
    {
        VKGuard.NotNull(options);

        var channelOptions = new BoundedChannelOptions(options.QueueCapacity)
        {
            FullMode = options.DropOldestOnFull
                ? BoundedChannelFullMode.DropOldest
                : BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = false
        };

        _channel = Channel.CreateBounded<VestigeAuditEnvelope>(channelOptions);
    }

    public ChannelReader<VestigeAuditEnvelope> Reader => _channel.Reader;

    public bool TryWrite(VestigeAuditEnvelope envelope) => _channel.Writer.TryWrite(envelope);

    public void Complete() => _channel.Writer.TryComplete();
}
