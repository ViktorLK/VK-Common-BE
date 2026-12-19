using VK.Blocks.Core;

namespace VK.Blocks.Messaging.AzureServiceBus;

/// <summary>
/// Configuration options for native Azure Service Bus messaging integration.
/// Follows [AP.04], [BB.05].
/// </summary>
public sealed partial record VKMessagingAzureServiceBusOptions : IVKBlockOptions
{
    /// <summary>
    /// Gets the Azure Service Bus connection string.
    /// </summary>
    public string ConnectionString { get; init; } = string.Empty;

    /// <summary>
    /// Gets the fully qualified namespace for managed identity auth (e.g. your-namespace.servicebus.windows.net).
    /// </summary>
    public string? FullyQualifiedNamespace { get; init; }

    /// <summary>
    /// Gets the default topic or queue name to publish events to.
    /// </summary>
    public string DefaultTopicOrQueue { get; init; } = "vk-events";

    /// <summary>
    /// Gets the default subscription name when listening on topics.
    /// </summary>
    public string SubscriptionName { get; init; } = "vk-default-sub";

    /// <summary>
    /// Gets the maximum concurrent calls for the processor.
    /// </summary>
    public int MaxConcurrentCalls { get; init; } = 8;

    /// <summary>
    /// Gets whether to automatically complete messages upon successful handler execution.
    /// </summary>
    public bool AutoCompleteMessages { get; init; } = false;
}

