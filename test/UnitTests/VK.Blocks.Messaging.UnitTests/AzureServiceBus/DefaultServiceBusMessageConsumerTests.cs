using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Messaging.AzureServiceBus;
using VK.Blocks.Messaging.AzureServiceBus.Consuming.Internal;

namespace VK.Blocks.Messaging.UnitTests.AzureServiceBus;

public sealed class DefaultServiceBusMessageConsumerTests
{
    private sealed class SimpleJsonSerializer : IVKJsonSerializer
    {
        public string Serialize<T>(T value) => JsonSerializer.Serialize(value);
        public T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json);
        public object? Deserialize(string json, Type type) => JsonSerializer.Deserialize(json, type);
        public byte[] SerializeToUtf8Bytes<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value);
        public T? Deserialize<T>(ReadOnlySpan<byte> utf8Json) => JsonSerializer.Deserialize<T>(utf8Json);
        public ValueTask<T?> DeserializeAsync<T>(Stream stream, CancellationToken cancellationToken = default)
            => JsonSerializer.DeserializeAsync<T>(stream, cancellationToken: cancellationToken);
        public Task SerializeAsync<T>(Stream stream, T value, CancellationToken cancellationToken = default)
            => JsonSerializer.SerializeAsync(stream, value, cancellationToken: cancellationToken);
    }

    private sealed class FixedGuidGenerator : IVKGuidGenerator
    {
        public Guid Create() => Guid.NewGuid();
    }

    [Fact]
    public async Task StartAndStopAsync_WithSubscription_ShouldCreateTopicProcessorAndManageLifecycle()
    {
        var isProcessing = false;
        var processorMock = new Mock<ServiceBusProcessor>();
        processorMock.Setup(p => p.IsProcessing).Returns(() => isProcessing);
        processorMock
            .Setup(p => p.StartProcessingAsync(It.IsAny<CancellationToken>()))
            .Callback(() => isProcessing = true)
            .Returns(Task.CompletedTask);
        processorMock
            .Setup(p => p.StopProcessingAsync(It.IsAny<CancellationToken>()))
            .Callback(() => isProcessing = false)
            .Returns(Task.CompletedTask);
        processorMock
            .Setup(p => p.CloseAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var clientMock = new Mock<ServiceBusClient>();
        clientMock
            .Setup(c => c.CreateProcessor("orders-topic", "orders-sub", It.IsAny<ServiceBusProcessorOptions>()))
            .Returns(processorMock.Object);

        var scopeFactoryMock = new Mock<IServiceScopeFactory>();

        await using var consumer = new DefaultServiceBusMessageConsumer(
            clientMock.Object,
            scopeFactoryMock.Object,
            new VKMessagingAzureServiceBusOptions
            {
                DefaultTopicOrQueue = "orders-topic",
                SubscriptionName = "orders-sub",
                MaxConcurrentCalls = 4
            },
            new SimpleJsonSerializer(),
            new FixedGuidGenerator(),
            NullLogger<DefaultServiceBusMessageConsumer>.Instance);

        await consumer.StartAsync();
        // Calling StartAsync again while processing should be idempotent
        await consumer.StartAsync();
        await consumer.StopAsync();
        // Calling StopAsync when already stopped should be a no-op
        await consumer.StopAsync();

        clientMock.Verify(
            c => c.CreateProcessor("orders-topic", "orders-sub", It.Is<ServiceBusProcessorOptions>(o => o.MaxConcurrentCalls == 4)),
            Times.Once);
        processorMock.Verify(p => p.StartProcessingAsync(It.IsAny<CancellationToken>()), Times.Once);
        processorMock.Verify(p => p.StopProcessingAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task StartAsync_WithoutSubscription_ShouldCreateQueueProcessor()
    {
        var processorMock = new Mock<ServiceBusProcessor>();
        processorMock.Setup(p => p.IsProcessing).Returns(false);
        processorMock.Setup(p => p.StartProcessingAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        processorMock.Setup(p => p.CloseAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var clientMock = new Mock<ServiceBusClient>();
        clientMock
            .Setup(c => c.CreateProcessor("orders-queue", It.IsAny<ServiceBusProcessorOptions>()))
            .Returns(processorMock.Object);

        await using var consumer = new DefaultServiceBusMessageConsumer(
            clientMock.Object,
            new Mock<IServiceScopeFactory>().Object,
            new VKMessagingAzureServiceBusOptions
            {
                DefaultTopicOrQueue = "orders-queue",
                SubscriptionName = ""
            },
            new SimpleJsonSerializer(),
            new FixedGuidGenerator(),
            NullLogger<DefaultServiceBusMessageConsumer>.Instance);

        await consumer.StartAsync();

        clientMock.Verify(c => c.CreateProcessor("orders-queue", It.IsAny<ServiceBusProcessorOptions>()), Times.Once);
        processorMock.Verify(p => p.StartProcessingAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
