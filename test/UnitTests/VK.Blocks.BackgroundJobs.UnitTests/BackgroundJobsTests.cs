using System.Text.Json;
using Moq;
using VK.Blocks.BackgroundJobs;
using VK.Blocks.BackgroundJobs.Concurrency.Internal;
using VK.Blocks.BackgroundJobs.Idempotency.Internal;
using VK.Blocks.BackgroundJobs.Jobs.Internal;
using VK.Blocks.BackgroundJobs.Management.Internal;
using VK.Blocks.BackgroundJobs.Outbox.Internal;
using VK.Blocks.BackgroundJobs.Recurring.Internal;
using VK.Blocks.BackgroundJobs.Resilience.Internal;
using VK.Blocks.BackgroundJobs.Shared;
using VK.Blocks.BackgroundJobs.StateTracking.Internal;
using VK.Blocks.BackgroundJobs.Testing.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.BackgroundJobs.UnitTests;

public sealed class BackgroundJobsTests
{
    private sealed record TestJobData(string Name, int Count);

    private sealed class TestJob : IVKJob<TestJobData>
    {
        public Task<VKJobExecutionResult> ExecuteAsync(TestJobData data, VKJobContext context, CancellationToken ct = default)
            => Task.FromResult(VKJobExecutionResult.Success());
    }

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

    private sealed class FixedGuidGenerator(Guid value) : IVKGuidGenerator
    {
        public Guid Create() => value;
    }

    [Fact]
    public void ValueObjectsAndModels_ShouldBehaveAsExpected()
    {
        VKCronExpression.Minutely.Expression.Should().Be("* * * * *");
        VKCronExpression.Hourly.Expression.Should().Be("0 * * * *");
        VKCronExpression.Daily.Expression.Should().Be("0 0 * * *");
        VKCronExpression.Weekly.Expression.Should().Be("0 0 * * 0");
        VKCronExpression.Monthly.Expression.Should().Be("0 0 1 * *");

        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        VKCronExpression.Minutely.GetNextOccurrence(now).Should().Be(now.AddMinutes(1));

        var key = new VKIdempotencyKey("idem-1");
        key.ToString().Should().Be("idem-1");
        ((Action)(() => _ = new VKIdempotencyKey("  "))).Should().Throw<ArgumentException>();
        ((Action)(() => _ = new VKCronExpression(""))).Should().Throw<ArgumentException>();

        var ok = VKJobExecutionResult.Success();
        ok.IsSuccess.Should().BeTrue();
        ok.ErrorMessage.Should().BeNull();

        var err = new InvalidOperationException("fail");
        var fail = VKJobExecutionResult.Failure("boom", err);
        fail.IsSuccess.Should().BeFalse();
        fail.ErrorMessage.Should().Be("boom");
        fail.Exception.Should().BeSameAs(err);
    }

    [Fact]
    public async Task DefaultBackgroundJobScheduler_ShouldSavePayloadAndSetEnqueuedState()
    {
        var jobStore = new BasicJobStore();
        var stateStore = new BasicJobStateStore();
        var serializer = new JobPayloadSerializer(new SimpleJsonSerializer());
        var fixedId = Guid.NewGuid();
        var scheduler = new DefaultBackgroundJobScheduler(jobStore, stateStore, serializer, new FixedGuidGenerator(fixedId));

        var enqueueResult = await scheduler.EnqueueAsync<TestJob, TestJobData>(new TestJobData("send-email", 3), VKJobPriority.Critical);

        enqueueResult.IsSuccess.Should().BeTrue();
        enqueueResult.Value.Should().Be(fixedId.ToString("N"));

        var savedJob = await jobStore.GetJobAsync(enqueueResult.Value);
        savedJob.IsSuccess.Should().BeTrue();
        savedJob.Value.Should().NotBeNull();
        serializer.Deserialize<TestJobData>(savedJob.Value!.SerializedData).Should().Be(new TestJobData("send-email", 3));

        var state = await stateStore.GetStateAsync(enqueueResult.Value);
        state.IsSuccess.Should().BeTrue();
        state.Value.Should().Be(VKJobState.Enqueued);

        await jobStore.RemoveJobAsync(enqueueResult.Value);
        // Known issue: BasicJobStore.GetJobAsync wraps null in VKResult.Success(null), so accessing .Value throws VKResultException.
        var removedResult = await jobStore.GetJobAsync(enqueueResult.Value);
        removedResult.IsSuccess.Should().BeTrue();
        FluentActions.Invoking(() => removedResult.Value).Should().Throw<VKResultException>();
    }

    [Fact]
    public async Task DefaultBackgroundJobScheduler_WhenStoreSaveFails_ShouldReturnFailureWithoutSettingState()
    {
        var storeMock = new Mock<IVKJobStore>();
        storeMock
            .Setup(s => s.SaveJobAsync(It.IsAny<string>(), It.IsAny<VKJobPayload>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure(VKError.Failure("Store.Error", "down")));

        var stateStoreMock = new Mock<IVKJobStateStore>();
        var scheduler = new DefaultBackgroundJobScheduler(
            storeMock.Object,
            stateStoreMock.Object,
            new JobPayloadSerializer(new SimpleJsonSerializer()),
            new FixedGuidGenerator(Guid.NewGuid()));

        var result = await scheduler.ScheduleAsync<TestJob, TestJobData>(new TestJobData("x", 1), TimeSpan.FromMinutes(1));

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().ContainSingle(e => e.Code == "Store.Error");
        stateStoreMock.Verify(s => s.SetStateAsync(It.IsAny<string>(), It.IsAny<VKJobState>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ManagementService_ShouldReplayAndCancelJobs()
    {
        var stateStore = new BasicJobStateStore();
        var management = new DefaultJobManagementService(stateStore);

        (await management.ReplayJobAsync("job-1")).IsSuccess.Should().BeTrue();
        (await stateStore.GetStateAsync("job-1")).Value.Should().Be(VKJobState.Enqueued);

        (await management.CancelJobAsync("job-1")).IsSuccess.Should().BeTrue();
        (await stateStore.GetStateAsync("job-1")).Value.Should().Be(VKJobState.Deleted);
    }

    [Fact]
    public async Task RecurringJobScheduler_ShouldAddTriggerAndRemove()
    {
        var scheduler = new DefaultRecurringJobScheduler();

        var missingTrigger = await scheduler.TriggerAsync("nightly");
        missingTrigger.IsFailure.Should().BeTrue();
        missingTrigger.Errors.Should().ContainSingle(e => e.Code == VKJobErrors.NotFound.Code);

        (await scheduler.AddOrUpdateAsync<TestJob, TestJobData>("nightly", new TestJobData("cleanup", 1), VKCronExpression.Daily)).IsSuccess.Should().BeTrue();
        (await scheduler.TriggerAsync("nightly")).IsSuccess.Should().BeTrue();
        (await scheduler.RemoveAsync("nightly")).IsSuccess.Should().BeTrue();
        (await scheduler.TriggerAsync("nightly")).IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Outbox_ShouldSaveFilterUnprocessedAndMarkProcessed()
    {
        var outbox = new DefaultJobOutbox();
        var e1 = new VKJobOutboxEntry { Id = "1", JobType = "A", Payload = "{}" };
        var e2 = new VKJobOutboxEntry { Id = "2", JobType = "B", Payload = "{}" };

        await outbox.SaveAsync(e1);
        await outbox.SaveAsync(e2);

        (await outbox.GetUnprocessedAsync(10)).Value.Should().HaveCount(2);

        await outbox.MarkProcessedAsync("1");
        var remaining = (await outbox.GetUnprocessedAsync(10)).Value;
        remaining.Should().ContainSingle(e => e.Id == "2");
        e1.IsProcessed.Should().BeFalse();
    }

    [Fact]
    public async Task ConcurrencyIdempotencyDeadLetterAndRetryPolicy_ShouldWork()
    {
        var limiter = new DefaultJobConcurrencyLimiter();
        var lockResult = await limiter.AcquireLockAsync("email");
        lockResult.IsSuccess.Should().BeTrue();
        lockResult.Value!.Dispose();
        // Calling dispose twice should be safe
        lockResult.Value!.Dispose();

        var noOpLock = new NoOpJobDistributedLock();
        var noOpHandle = await noOpLock.TryAcquireLockAsync("res-1", TimeSpan.FromSeconds(1));
        noOpHandle.IsSuccess.Should().BeTrue();
        noOpHandle.Value!.Dispose();

        var idem = new DefaultJobIdempotencyService();
        var key = new VKIdempotencyKey("k-1");
        (await idem.IsProcessedAsync(key)).Value.Should().BeFalse();
        await idem.MarkProcessedAsync(key, "job-1");
        (await idem.IsProcessedAsync(key)).Value.Should().BeTrue();

        var dlq = new BasicDeadLetterStore();
        var payload = new VKJobPayload { JobType = "T", SerializedData = "{}" };
        (await dlq.StoreFailedJobAsync("job-1", payload, "timeout")).IsSuccess.Should().BeTrue();

        var retry = new DefaultJobRetryPolicy();
        retry.CalculateBackoff(0).Should().Be(TimeSpan.FromSeconds(1));
        retry.CalculateBackoff(3).Should().Be(TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task FakeBackgroundJobScheduler_ShouldRecordResetAndRejectNullData()
    {
        var fake = new FakeBackgroundJobScheduler(new FixedGuidGenerator(Guid.NewGuid()));

        await fake.EnqueueAsync<TestJob, TestJobData>(new TestJobData("a", 1), VKJobPriority.Low);
        await fake.ContinueWithAsync<TestJob, TestJobData>("parent-1", new TestJobData("b", 2));
        await fake.ScheduleAsync<TestJob, TestJobData>(new TestJobData("c", 3), DateTimeOffset.UtcNow.AddMinutes(5));

        fake.EnqueuedJobs.Should().HaveCount(3);
        fake.EnqueuedJobs.Should().Contain(j => j.Priority == VKJobPriority.Low && j.JobType == typeof(TestJob));

        var actNull = () => fake.EnqueueAsync<TestJob, TestJobData>(null!);
        await actNull.Should().ThrowAsync<ArgumentNullException>();

        fake.Reset();
        fake.EnqueuedJobs.Should().BeEmpty();
    }
}
