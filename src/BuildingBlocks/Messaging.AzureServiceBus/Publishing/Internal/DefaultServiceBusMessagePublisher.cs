using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.Messaging.AzureServiceBus.Common.Diagnostics.Internal;

namespace VK.Blocks.Messaging.AzureServiceBus.Publishing.Internal;

/// <summary>
/// Native Azure Service Bus message publisher and command sender.
/// Implements IVKMessagePublisher and IVKCommandSender with typed envelope mapping.
/// Follows [AP.01], [CS.01], [CS.03], [CS.06], [OR.01].
/// </summary>
internal sealed class DefaultServiceBusMessagePublisher : IVKMessagePublisher, IVKCommandSender, IAsyncDisposable
{
    private readonly ServiceBusClient _client;
    private readonly VKMessagingAzureServiceBusOptions _options;
    private readonly IVKJsonSerializer _jsonSerializer;
    private readonly TimeProvider _timeProvider;
    private readonly IVKGuidGenerator _guidGenerator;
    private readonly ILogger<DefaultServiceBusMessagePublisher> _logger;
    private readonly ConcurrentDictionary<string, ServiceBusSender> _senders = new();

    public DefaultServiceBusMessagePublisher(
        ServiceBusClient client,
        VKMessagingAzureServiceBusOptions options,
        IVKJsonSerializer jsonSerializer,
        TimeProvider timeProvider,
        IVKGuidGenerator guidGenerator,
        ILogger<DefaultServiceBusMessagePublisher> logger)
    {
        _client = VKGuard.NotNull(client); // [AP.01]
        _options = VKGuard.NotNull(options); // [AP.01]
        _jsonSerializer = VKGuard.NotNull(jsonSerializer); // [AP.01]
        _timeProvider = VKGuard.NotNull(timeProvider); // [AP.01]
        _guidGenerator = VKGuard.NotNull(guidGenerator); // [AP.01]
        _logger = VKGuard.NotNull(logger); // [AP.01]
    }

    /// <inheritdoc />
    public async Task<VKResult> PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        where TEvent : class, IVKEvent
    {
        VKGuard.NotNull(@event); // [AP.01]

        var messageId = _guidGenerator.Create(); // [CS.06]
        var topicName = _options.DefaultTopicOrQueue;
        var messageType = typeof(TEvent).AssemblyQualifiedName ?? typeof(TEvent).FullName ?? typeof(TEvent).Name;
        var traceId = Activity.Current?.TraceId.ToString() ?? messageId.ToString();

        try
        {
            var bodyBytes = _jsonSerializer.SerializeToUtf8Bytes(@event);
            var sbMessage = new ServiceBusMessage(new BinaryData(bodyBytes))
            {
                MessageId = messageId.ToString(),
                Subject = typeof(TEvent).Name,
                ContentType = "application/json",
                CorrelationId = Activity.Current?.Id ?? messageId.ToString()
            };

            sbMessage.ApplicationProperties["VK-MessageType"] = messageType;
            sbMessage.ApplicationProperties["VK-Timestamp"] = _timeProvider.GetUtcNow().ToString("O"); // [CS.06]
            sbMessage.ApplicationProperties["VK-TraceId"] = traceId;

            var sender = GetSender(topicName);
            await sender.SendMessageAsync(sbMessage, cancellationToken).ConfigureAwait(false); // [CS.03]

            _logger.MessagePublished(topicName, messageId.ToString(), traceId); // [OR.01]
            return VKResult.Success(); // [CS.01]
        }
        catch (Exception ex)
        {
            _logger.MessagePublishFailed(topicName, messageId.ToString(), traceId, ex.Message); // [OR.01]
            return VKResult.Failure(VKMessagingErrors.Bus.PublishFailed); // [CS.01]
        }
    }

    /// <inheritdoc />
    public async Task<VKResult> SendAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default)
        where TCommand : class, IVKCommand
    {
        VKGuard.NotNull(command); // [AP.01]

        var messageId = _guidGenerator.Create(); // [CS.06]
        var destination = _options.DefaultTopicOrQueue;
        var messageType = typeof(TCommand).AssemblyQualifiedName ?? typeof(TCommand).FullName ?? typeof(TCommand).Name;
        var traceId = Activity.Current?.TraceId.ToString() ?? messageId.ToString();

        try
        {
            var bodyBytes = _jsonSerializer.SerializeToUtf8Bytes(command);
            var sbMessage = new ServiceBusMessage(new BinaryData(bodyBytes))
            {
                MessageId = messageId.ToString(),
                Subject = typeof(TCommand).Name,
                ContentType = "application/json",
                CorrelationId = Activity.Current?.Id ?? messageId.ToString()
            };

            sbMessage.ApplicationProperties["VK-MessageType"] = messageType;
            sbMessage.ApplicationProperties["VK-Timestamp"] = _timeProvider.GetUtcNow().ToString("O"); // [CS.06]
            sbMessage.ApplicationProperties["VK-TraceId"] = traceId;

            var sender = GetSender(destination);
            await sender.SendMessageAsync(sbMessage, cancellationToken).ConfigureAwait(false); // [CS.03]

            _logger.MessagePublished(destination, messageId.ToString(), traceId); // [OR.01]
            return VKResult.Success(); // [CS.01]
        }
        catch (Exception ex)
        {
            _logger.MessagePublishFailed(destination, messageId.ToString(), traceId, ex.Message); // [OR.01]
            return VKResult.Failure(VKMessagingErrors.Bus.SendFailed); // [CS.01]
        }
    }

    private ServiceBusSender GetSender(string queueOrTopic)
    {
        return _senders.GetOrAdd(queueOrTopic, name => _client.CreateSender(name));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var sender in _senders.Values)
        {
            await sender.DisposeAsync().ConfigureAwait(false); // [CS.03]
        }
        _senders.Clear();
    }
}
