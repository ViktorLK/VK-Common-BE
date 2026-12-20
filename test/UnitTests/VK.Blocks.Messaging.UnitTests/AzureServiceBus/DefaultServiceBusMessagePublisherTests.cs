using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Messaging.AzureServiceBus;
using VK.Blocks.Messaging.AzureServiceBus.Publishing.Internal;
using VK.Blocks.Testing;

namespace VK.Blocks.Messaging.UnitTests.AzureServiceBus;

public sealed class DefaultServiceBusMessagePublisherTests
{
    public sealed record SampleEvent(string OrderId) : IVKEvent { public Guid MessageId { get; } = Guid.NewGuid(); public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }
    public sealed record SampleCommand(string OrderId) : IVKCommand { public Guid MessageId { get; } = Guid.NewGuid(); public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }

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

    private sealed class FixedGuidGenerator(Guid id) : IVKGuidGenerator
    {
        public Guid Create() => id;
    }

    [Fact]
    public async Task PublishAsync_ShouldSerializeEnvelopeAndSendMessage()
    {
        var messageId = Guid.NewGuid();
        var fixedTime = new DateTimeOffset(2026, 7, 1, 8, 30, 0, TimeSpan.Zero);

        ServiceBusMessage? captured = null;
        var senderMock = new Mock<ServiceBusSender>();
        senderMock
            .Setup(s => s.SendMessageAsync(It.IsAny<ServiceBusMessage>(), It.IsAny<CancellationToken>()))
            .Callback<ServiceBusMessage, CancellationToken>((m, _) => captured = m)
            .Returns(Task.CompletedTask);
        senderMock.Setup(s => s.DisposeAsync()).Returns(ValueTask.CompletedTask);

        var clientMock = new Mock<ServiceBusClient>();
        clientMock.Setup(c => c.CreateSender("vk-orders")).Returns(senderMock.Object);

        await using var publisher = new DefaultServiceBusMessagePublisher(
            clientMock.Object,
            new VKMessagingAzureServiceBusOptions { DefaultTopicOrQueue = "vk-orders" },
            new SimpleJsonSerializer(),
            new VKFakeTimeProvider(fixedTime),
            new FixedGuidGenerator(messageId),
            NullLogger<DefaultServiceBusMessagePublisher>.Instance);

        var result = await publisher.PublishAsync(new SampleEvent("ORD-1"));

        result.IsSuccess.Should().BeTrue();
        captured.Should().NotBeNull();
        captured!.MessageId.Should().Be(messageId.ToString());
        captured.Subject.Should().Be(nameof(SampleEvent));
        captured.ContentType.Should().Be("application/json");
        captured.ApplicationProperties["VK-MessageType"].Should().Be(typeof(SampleEvent).AssemblyQualifiedName);
        captured.ApplicationProperties["VK-Timestamp"].Should().Be(fixedTime.ToString("O"));
        captured.Body.ToString().Should().Contain("ORD-1");

        // Second call should reuse cached sender
        await publisher.PublishAsync(new SampleEvent("ORD-2"));
        clientMock.Verify(c => c.CreateSender("vk-orders"), Times.Once);
    }

    [Fact]
    public async Task PublishAsync_WhenTransportThrows_ShouldReturnPublishFailedError()
    {
        var senderMock = new Mock<ServiceBusSender>();
        senderMock
            .Setup(s => s.SendMessageAsync(It.IsAny<ServiceBusMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Service Bus unavailable"));
        senderMock.Setup(s => s.DisposeAsync()).Returns(ValueTask.CompletedTask);

        var clientMock = new Mock<ServiceBusClient>();
        clientMock.Setup(c => c.CreateSender("vk-events")).Returns(senderMock.Object);

        await using var publisher = new DefaultServiceBusMessagePublisher(
            clientMock.Object,
            new VKMessagingAzureServiceBusOptions(),
            new SimpleJsonSerializer(),
            new VKFakeTimeProvider(),
            new FixedGuidGenerator(Guid.NewGuid()),
            NullLogger<DefaultServiceBusMessagePublisher>.Instance);

        var result = await publisher.PublishAsync(new SampleEvent("ORD-ERR"));

        result.IsFailure.Should().BeTrue();
        result.FirstError.Should().Be(VKMessagingErrors.Bus.PublishFailed);
    }

    [Fact]
    public async Task SendAsync_ShouldSendCommandAndHandleTransportFailure()
    {
        var senderMock = new Mock<ServiceBusSender>();
        var callCount = 0;
        senderMock
            .Setup(s => s.SendMessageAsync(It.IsAny<ServiceBusMessage>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                callCount++;
                return callCount == 1
                    ? Task.CompletedTask
                    : Task.FromException(new TimeoutException("network timeout"));
            });
        senderMock.Setup(s => s.DisposeAsync()).Returns(ValueTask.CompletedTask);

        var clientMock = new Mock<ServiceBusClient>();
        clientMock.Setup(c => c.CreateSender("vk-commands")).Returns(senderMock.Object);

        await using var publisher = new DefaultServiceBusMessagePublisher(
            clientMock.Object,
            new VKMessagingAzureServiceBusOptions { DefaultTopicOrQueue = "vk-commands" },
            new SimpleJsonSerializer(),
            new VKFakeTimeProvider(),
            new FixedGuidGenerator(Guid.NewGuid()),
            NullLogger<DefaultServiceBusMessagePublisher>.Instance);

        var ok = await publisher.SendAsync(new SampleCommand("CMD-1"));
        ok.IsSuccess.Should().BeTrue();

        var fail = await publisher.SendAsync(new SampleCommand("CMD-2"));
        fail.IsFailure.Should().BeTrue();
        fail.FirstError.Should().Be(VKMessagingErrors.Bus.SendFailed);
    }
}
