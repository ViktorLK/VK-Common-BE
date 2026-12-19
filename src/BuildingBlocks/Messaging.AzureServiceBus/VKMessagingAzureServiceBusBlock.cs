using VK.Blocks.Core;
using VK.Blocks.Messaging;

namespace VK.Blocks.Messaging.AzureServiceBus;

/// <summary>
/// Marker for Messaging.AzureServiceBus building block.
/// Follows [BB.02], [AP.01].
/// </summary>
[VKBlockMarker(Dependencies = [typeof(VKMessagingBlock)])]
public sealed partial class VKMessagingAzureServiceBusBlock
{
}

