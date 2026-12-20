using VK.Blocks.Core;

namespace VK.Blocks.Messaging.UnitTests.Common;

public sealed class InMemoryMessageBusAndModelsTests
{
    private sealed record OrderPlacedEvent(Guid OrderId, decimal Total) : IVKEvent { public Guid MessageId { get; } = Guid.NewGuid(); public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }
    private sealed record CancelOrderCommand(Guid OrderId) : IVKCommand { public Guid MessageId { get; } = Guid.NewGuid(); public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }

    [Fact]
    public async Task InMemoryMessageBus_PublishAndSend_ShouldEnqueueAndClear()
    {
        var bus = new InMemoryMessageBus();
        var evt = new OrderPlacedEvent(Guid.NewGuid(), 120.5m);
        var cmd = new CancelOrderCommand(Guid.NewGuid());

        var pubResult = await bus.PublishAsync(evt);
        var sendResult = await bus.SendAsync(cmd);

        pubResult.IsSuccess.Should().BeTrue();
        sendResult.IsSuccess.Should().BeTrue();
        bus.PublishedEvents.Should().ContainSingle().Which.Should().Be(evt);
        bus.SentCommands.Should().ContainSingle().Which.Should().Be(cmd);

        bus.Clear();
        bus.PublishedEvents.Should().BeEmpty();
        bus.SentCommands.Should().BeEmpty();
    }

    [Fact]
    public async Task InMemoryMessageBus_NullMessage_ShouldThrowArgumentNullException()
    {
        var bus = new InMemoryMessageBus();

        var pubAct = () => bus.PublishAsync<OrderPlacedEvent>(null!);
        var sendAct = () => bus.SendAsync<CancelOrderCommand>(null!);

        await pubAct.Should().ThrowAsync<ArgumentNullException>();
        await sendAct.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void ModelsAndOptions_ShouldHaveExpectedDefaultsAndValueEquality()
    {
        var retry = new VKRetryPolicy();
        retry.MaxRetryCount.Should().Be(3);
        retry.InitialInterval.Should().Be(TimeSpan.FromSeconds(1));
        retry.BackoffExponent.Should().Be(2.0);

        var backpressure = new VKBackpressureOptions();
        backpressure.PrefetchCount.Should().Be(16);
        backpressure.ConcurrentConsumerLimit.Should().Be(8);

        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var envelope = new VKMessageEnvelope
        {
            MessageId = id,
            MessageType = nameof(OrderPlacedEvent),
            Timestamp = now,
            CorrelationId = "corr-1",
            TenantId = "tenant-1",
            Headers = new Dictionary<string, string> { ["x-source"] = "orders" }
        };

        envelope.MessageId.Should().Be(id);
        envelope.Headers["x-source"].Should().Be("orders");
    }

    [Fact]
    public void VKMessagingErrors_ShouldFollowModuleCategoryReasonConvention()
    {
        VKMessagingErrors.Outbox.WriteFailed.Code.Should().Be("Messaging.Outbox.WriteFailed");
        VKMessagingErrors.Outbox.DispatchFailed.Code.Should().Be("Messaging.Outbox.DispatchFailed");
        VKMessagingErrors.Outbox.MessageNotFound.Code.Should().Be("Messaging.Outbox.MessageNotFound");
        VKMessagingErrors.EventStore.ConcurrencyConflict.Code.Should().Be("Messaging.EventStore.ConcurrencyConflict");
        VKMessagingErrors.Bus.PublishFailed.Code.Should().Be("Messaging.Bus.PublishFailed");
        VKMessagingErrors.Bus.SendFailed.Code.Should().Be("Messaging.Bus.SendFailed");
        VKMessagingErrors.Bus.ConsumerFailed.Code.Should().Be("Messaging.Bus.ConsumerFailed");
        VKMessagingErrors.Serialization.SerializationFailed.Code.Should().Be("Messaging.Serialization.SerializationFailed");
        VKMessagingErrors.Serialization.DeserializationFailed.Code.Should().Be("Messaging.Serialization.DeserializationFailed");
    }
}
