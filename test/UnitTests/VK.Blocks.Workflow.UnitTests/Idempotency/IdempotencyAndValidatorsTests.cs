using System.Text.Json;
using VK.Blocks.Core;
using VK.Blocks.Workflow.Idempotency.Internal;
using VK.Blocks.Workflow.Recovery.Internal;

namespace VK.Blocks.Workflow.UnitTests.Idempotency;

public sealed class IdempotencyAndValidatorsTests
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

    [Fact]
    public void DefaultIdempotencyKeyGenerator_ShouldGenerateDeterministicLowercaseSha256Hex()
    {
        var generator = new DefaultIdempotencyKeyGenerator(new SimpleJsonSerializer());
        var payload = new { OrderId = 42, Amount = 99.5m };

        var key1 = generator.GenerateKey("Checkout", payload);
        var key2 = generator.GenerateKey("Checkout", payload);
        var differentWorkflowKey = generator.GenerateKey("Refund", payload);

        key1.Should().Be(key2);
        key1.Should().HaveLength(64);
        key1.Should().MatchRegex("^[0-9a-f]{64}$");
        key1.Should().NotBe(differentWorkflowKey);
    }

    [Theory]
    [InlineData(VKWorkflowState.Pending, VKWorkflowState.Processing, true)]
    [InlineData(VKWorkflowState.Pending, VKWorkflowState.Failed, true)]
    [InlineData(VKWorkflowState.Pending, VKWorkflowState.Completed, false)]
    [InlineData(VKWorkflowState.Processing, VKWorkflowState.Completed, true)]
    [InlineData(VKWorkflowState.Processing, VKWorkflowState.Suspended, true)]
    [InlineData(VKWorkflowState.Processing, VKWorkflowState.Compensating, true)]
    [InlineData(VKWorkflowState.Processing, VKWorkflowState.TimeoutFailed, true)]
    [InlineData(VKWorkflowState.Suspended, VKWorkflowState.Processing, true)]
    [InlineData(VKWorkflowState.Suspended, VKWorkflowState.Completed, false)]
    [InlineData(VKWorkflowState.Compensating, VKWorkflowState.Failed, true)]
    [InlineData(VKWorkflowState.Compensating, VKWorkflowState.CompensationFailed, true)]
    [InlineData(VKWorkflowState.Completed, VKWorkflowState.Failed, false)]
    [InlineData(VKWorkflowState.Failed, VKWorkflowState.Processing, false)]
    [InlineData(VKWorkflowState.CompensationFailed, VKWorkflowState.Failed, false)]
    [InlineData(VKWorkflowState.TimeoutFailed, VKWorkflowState.Processing, false)]
    public void VKWorkflowDefinition_ValidateTransition_ShouldEnforceStateMachineWhitelist(
        VKWorkflowState from,
        VKWorkflowState to,
        bool expectedAllowed)
    {
        VKWorkflowDefinition.CanTransition(from, to).Should().Be(expectedAllowed);

        var result = VKWorkflowDefinition.ValidateTransition(from, to);
        result.IsSuccess.Should().Be(expectedAllowed);
        if (!expectedAllowed)
        {
            result.FirstError.Code.Should().Be("Workflow.InvalidStateTransition");
        }
    }

    [Fact]
    public void VKWorkflowId_EmptyGuid_ShouldThrowArgumentException()
    {
        var act = () => new VKWorkflowId(Guid.Empty);
        act.Should().Throw<ArgumentException>();

        var guid = Guid.NewGuid();
        VKWorkflowId id = guid;
        Guid roundTrip = id;
        roundTrip.Should().Be(guid);
        id.ToString().Should().Be(guid.ToString());
    }

    [Fact]
    public void VKWorkflowOptionsValidator_ShouldValidateBounds()
    {
        var validator = new VKWorkflowOptionsValidator();

        validator.Validate(null, new VKWorkflowOptions()).Succeeded.Should().BeTrue();
        validator.Validate(null, null!).Failed.Should().BeTrue();
        validator.Validate(null, new VKWorkflowOptions { DefaultTimeoutThresholdSeconds = 0 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKWorkflowOptions { MaxCompensationRetries = -1 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKWorkflowOptions { OrphanScanIntervalSeconds = 0 }).Failed.Should().BeTrue();
    }

    [Fact]
    public void VKCompensationOptionsValidator_ShouldValidateBounds()
    {
        var validator = new VKCompensationOptionsValidator();

        validator.Validate(null, new VKCompensationOptions()).Succeeded.Should().BeTrue();
        validator.Validate(null, null!).Failed.Should().BeTrue();
        validator.Validate(null, new VKCompensationOptions { MaxRetries = -1 }).Failed.Should().BeTrue();
        validator.Validate(null, new VKCompensationOptions { RetryBaseDelayMs = -10 }).Failed.Should().BeTrue();
    }

    [Fact]
    public async Task WorkflowOrphanScanJobQueue_ShouldEnqueueAndDequeueInFifoOrder()
    {
        var queue = new WorkflowOrphanScanJobQueue();
        var now = DateTimeOffset.UtcNow;
        var first = new VKWorkflowInstance
        {
            Id = VKWorkflowId.New(),
            TraceId = "orphan-a",
            WorkflowName = "WF",
            CreatedAt = now
        };
        var second = new VKWorkflowInstance
        {
            Id = VKWorkflowId.New(),
            TraceId = "orphan-b",
            WorkflowName = "WF",
            CreatedAt = now
        };

        await queue.EnqueueAsync(first, CancellationToken.None);
        await queue.EnqueueAsync(second, CancellationToken.None);

        var out1 = await queue.DequeueAsync(CancellationToken.None);
        var out2 = await queue.DequeueAsync(CancellationToken.None);

        out1.TraceId.Should().Be("orphan-a");
        out2.TraceId.Should().Be("orphan-b");
    }
}
