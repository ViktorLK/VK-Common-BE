using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VK.Blocks.Core;
using VK.Blocks.Messaging.AzureServiceBus.Common.Diagnostics.Internal;

namespace VK.Blocks.Messaging.AzureServiceBus.Consuming.Internal;

/// <summary>
/// Native Azure Service Bus message consumer host and dispatcher.
/// Listens to Service Bus topics/queues, wraps payloads in VKMessageEnvelope,
/// and dispatches to registered IVKEventHandler{TEvent} instances.
/// Follows [AP.01], [CS.01], [CS.03], [CS.06], [OR.01].
/// </summary>
internal sealed class DefaultServiceBusMessageConsumer : IVKMessageConsumer, IHostedService, IAsyncDisposable
{
    private readonly ServiceBusClient _client;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly VKMessagingAzureServiceBusOptions _options;
    private readonly IVKJsonSerializer _jsonSerializer;
    private readonly IVKGuidGenerator _guidGenerator;
    private readonly ILogger<DefaultServiceBusMessageConsumer> _logger;

    private ServiceBusProcessor? _processor;
    private static readonly ConcurrentDictionary<string, Type?> TypeCache = new();
    private static readonly ConcurrentDictionary<Type, Func<object, object, VKMessageEnvelope, CancellationToken, Task>> HandlerInvokers = new();

    public DefaultServiceBusMessageConsumer(
        ServiceBusClient client,
        IServiceScopeFactory scopeFactory,
        VKMessagingAzureServiceBusOptions options,
        IVKJsonSerializer jsonSerializer,
        IVKGuidGenerator guidGenerator,
        ILogger<DefaultServiceBusMessageConsumer> logger)
    {
        _client = VKGuard.NotNull(client); // [AP.01]
        _scopeFactory = VKGuard.NotNull(scopeFactory); // [AP.01]
        _options = VKGuard.NotNull(options); // [AP.01]
        _jsonSerializer = VKGuard.NotNull(jsonSerializer); // [AP.01]
        _guidGenerator = VKGuard.NotNull(guidGenerator); // [AP.01]
        _logger = VKGuard.NotNull(logger); // [AP.01]
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_processor == null)
        {
            var processorOptions = new ServiceBusProcessorOptions
            {
                MaxConcurrentCalls = _options.MaxConcurrentCalls,
                AutoCompleteMessages = _options.AutoCompleteMessages
            };

            if (!string.IsNullOrWhiteSpace(_options.SubscriptionName))
            {
                _processor = _client.CreateProcessor(
                    _options.DefaultTopicOrQueue,
                    _options.SubscriptionName,
                    processorOptions);
            }
            else
            {
                _processor = _client.CreateProcessor(
                    _options.DefaultTopicOrQueue,
                    processorOptions);
            }

            _processor.ProcessMessageAsync += ProcessMessageAsync;
            _processor.ProcessErrorAsync += ProcessErrorAsync;
        }

        if (!_processor.IsProcessing)
        {
            await _processor.StartProcessingAsync(cancellationToken).ConfigureAwait(false); // [CS.03]
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_processor != null && _processor.IsProcessing)
        {
            await _processor.StopProcessingAsync(cancellationToken).ConfigureAwait(false); // [CS.03]
        }
    }

    private async Task ProcessMessageAsync(ProcessMessageEventArgs args)
    {
        var message = args.Message;
        var messageId = message.MessageId;
        var traceId = message.ApplicationProperties.TryGetValue("VK-TraceId", out var tId)
            ? tId?.ToString() ?? messageId
            : messageId;

        var messageTypeStr = message.ApplicationProperties.TryGetValue("VK-MessageType", out var mt)
            ? mt?.ToString() ?? message.Subject
            : message.Subject;

        var envelope = new VKMessageEnvelope
        {
            MessageId = Guid.TryParse(messageId, out var parsedGuid) ? parsedGuid : _guidGenerator.Create(), // [CS.06]
            MessageType = messageTypeStr,
            CorrelationId = message.CorrelationId,
            Timestamp = message.ApplicationProperties.TryGetValue("VK-Timestamp", out var ts) && DateTimeOffset.TryParse(ts?.ToString(), out var dt)
                ? dt
                : message.EnqueuedTime,
            TenantId = message.ApplicationProperties.TryGetValue("VK-TenantId", out var tid) ? tid?.ToString() : null,
            TraceContext = message.ApplicationProperties.TryGetValue("VK-TraceContext", out var tc) ? tc?.ToString() : null,
            Headers = message.ApplicationProperties.ToDictionary(k => k.Key, v => v.Value?.ToString() ?? string.Empty)
        };

        var eventType = ResolveType(messageTypeStr);
        if (eventType == null)
        {
            _logger.MessageProcessingFailed(messageId, traceId, $"Unknown message type: {messageTypeStr}"); // [OR.01]
            await args.DeadLetterMessageAsync(message, "UnknownMessageType", $"Type '{messageTypeStr}' could not be resolved.", args.CancellationToken).ConfigureAwait(false); // [CS.03]
            return;
        }

        object? eventPayload;
        try
        {
            eventPayload = _jsonSerializer.Deserialize(message.Body.ToString(), eventType);
        }
        catch (Exception ex)
        {
            _logger.MessageProcessingFailed(messageId, traceId, $"Deserialization failed: {ex.Message}"); // [OR.01]
            await args.DeadLetterMessageAsync(message, "DeserializationFailed", ex.Message, args.CancellationToken).ConfigureAwait(false); // [CS.03]
            return;
        }

        if (eventPayload == null)
        {
            _logger.MessageProcessingFailed(messageId, traceId, "Deserialized event payload was null."); // [OR.01]
            await args.DeadLetterMessageAsync(message, "PayloadNull", "Payload deserialized to null.", args.CancellationToken).ConfigureAwait(false); // [CS.03]
            return;
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var handlerType = typeof(IVKEventHandler<>).MakeGenericType(eventType);
            var handlers = scope.ServiceProvider.GetServices(handlerType);

            var invoker = GetOrAddInvoker(eventType);
            foreach (var handler in handlers)
            {
                if (handler != null)
                {
                    await invoker(handler, eventPayload, envelope, args.CancellationToken).ConfigureAwait(false); // [CS.03]
                }
            }

            if (!_options.AutoCompleteMessages)
            {
                await args.CompleteMessageAsync(message, args.CancellationToken).ConfigureAwait(false); // [CS.03]
            }

            _logger.MessageProcessed(messageId, traceId); // [OR.01]
        }
        catch (Exception ex)
        {
            _logger.MessageProcessingFailed(messageId, traceId, ex.Message); // [OR.01]
            await args.AbandonMessageAsync(message, cancellationToken: args.CancellationToken).ConfigureAwait(false); // [CS.03]
            throw;
        }
    }

    private Task ProcessErrorAsync(ProcessErrorEventArgs args)
    {
        _logger.MessageProcessingFailed("servicebus-transport", Activity.Current?.Id ?? "none", args.Exception.Message); // [OR.01]
        return Task.CompletedTask;
    }

    private static Type? ResolveType(string typeName)
    {
        return TypeCache.GetOrAdd(typeName, name =>
        {
            var type = Type.GetType(name);
            if (type != null) return type;

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = assembly.GetType(name);
                if (type != null) return type;
            }
            return null;
        });
    }

    private static Func<object, object, VKMessageEnvelope, CancellationToken, Task> GetOrAddInvoker(Type eventType)
    {
        return HandlerInvokers.GetOrAdd(eventType, t =>
        {
            var handlerParam = Expression.Parameter(typeof(object), "handler");
            var eventParam = Expression.Parameter(typeof(object), "event");
            var envelopeParam = Expression.Parameter(typeof(VKMessageEnvelope), "envelope");
            var ctParam = Expression.Parameter(typeof(CancellationToken), "ct");

            var typedHandlerType = typeof(IVKEventHandler<>).MakeGenericType(t);
            var castHandler = Expression.Convert(handlerParam, typedHandlerType);
            var castEvent = Expression.Convert(eventParam, t);

            var method = typedHandlerType.GetMethod(nameof(IVKEventHandler<IVKEvent>.HandleAsync))!;
            var call = Expression.Call(castHandler, method, castEvent, envelopeParam, ctParam);

            return Expression.Lambda<Func<object, object, VKMessageEnvelope, CancellationToken, Task>>(
                call, handlerParam, eventParam, envelopeParam, ctParam).Compile();
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_processor != null)
        {
            await _processor.DisposeAsync().ConfigureAwait(false); // [CS.03]
            _processor = null;
        }
    }
}
