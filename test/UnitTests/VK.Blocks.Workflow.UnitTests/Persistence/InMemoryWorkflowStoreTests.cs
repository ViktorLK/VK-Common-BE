using VK.Blocks.Core;
using VK.Blocks.Workflow.Persistence.Internal;

namespace VK.Blocks.Workflow.UnitTests.Persistence;

public sealed class InMemoryWorkflowStoreTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static VKWorkflowInstance CreateInstance(
        string traceId = "trace-1",
        string workflowName = "OrderWorkflow",
        VKWorkflowState state = VKWorkflowState.Pending,
        int definitionVersion = 1,
        VKWorkflowId? parentId = null,
        string? correlationId = null,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? nextTimeoutAt = null)
    {
        var created = createdAt ?? BaseTime;
        return new VKWorkflowInstance
        {
            Id = VKWorkflowId.New(),
            TraceId = traceId,
            CorrelationId = correlationId,
            WorkflowName = workflowName,
            DefinitionVersion = definitionVersion,
            ParentWorkflowId = parentId,
            CurrentState = state,
            CreatedAt = created,
            UpdatedAt = created,
            NextTimeoutAt = nextTimeoutAt ?? created.AddMinutes(5)
        };
    }

    [Fact]
    public async Task CreateAndGet_ShouldPersistAndRetrieveByIdAndTraceId()
    {
        var store = new InMemoryWorkflowStore();
        var instance = CreateInstance(traceId: "trace-create-1");

        var createResult = await store.CreateAsync(instance, CancellationToken.None);
        createResult.IsSuccess.Should().BeTrue();

        var byId = await store.GetByIdAsync(instance.Id, CancellationToken.None);
        byId.IsSuccess.Should().BeTrue();
        byId.Value.Should().BeEquivalentTo(instance);

        var byTrace = await store.GetByTraceIdAsync("trace-create-1", "OrderWorkflow", CancellationToken.None);
        byTrace.IsSuccess.Should().BeTrue();
        byTrace.Value.Should().BeEquivalentTo(instance);
    }

    [Fact]
    public async Task CreateAsync_WithDuplicateTraceId_ShouldReturnDuplicateTraceIdError()
    {
        var store = new InMemoryWorkflowStore();
        var first = CreateInstance(traceId: "dup-trace");
        var second = CreateInstance(traceId: "dup-trace");

        (await store.CreateAsync(first, CancellationToken.None)).IsSuccess.Should().BeTrue();

        var duplicateResult = await store.CreateAsync(second, CancellationToken.None);
        duplicateResult.IsFailure.Should().BeTrue();
        duplicateResult.FirstError.Should().Be(VKWorkflowErrors.DuplicateTraceId);
    }

    [Fact]
    public async Task GetByIdAndTraceId_WhenMissing_ShouldReturnNotFound()
    {
        var store = new InMemoryWorkflowStore();

        var byId = await store.GetByIdAsync(VKWorkflowId.New(), CancellationToken.None);
        byId.IsFailure.Should().BeTrue();
        byId.FirstError.Should().Be(VKWorkflowErrors.NotFound);

        var byTrace = await store.GetByTraceIdAsync("missing-trace", "OrderWorkflow", CancellationToken.None);
        byTrace.IsFailure.Should().BeTrue();
        byTrace.FirstError.Should().Be(VKWorkflowErrors.NotFound);
    }

    [Fact]
    public async Task UpdateAsync_WithValidTransition_ShouldIncrementVersionAndPersist()
    {
        var store = new InMemoryWorkflowStore();
        var instance = CreateInstance(traceId: "trace-cas");
        await store.CreateAsync(instance, CancellationToken.None);

        var processing = instance with
        {
            CurrentState = VKWorkflowState.Processing,
            UpdatedAt = BaseTime.AddSeconds(5)
        };

        var updateResult = await store.UpdateAsync(processing, VKWorkflowState.Pending, CancellationToken.None);
        updateResult.IsSuccess.Should().BeTrue();

        var stored = await store.GetByIdAsync(instance.Id, CancellationToken.None);
        stored.Value!.CurrentState.Should().Be(VKWorkflowState.Processing);
        stored.Value!.Version.Should().Be(2);
    }

    [Fact]
    public async Task UpdateAsync_WithStateOrVersionConflict_ShouldReturnConcurrentExecutionConflict()
    {
        var store = new InMemoryWorkflowStore();
        var instance = CreateInstance(traceId: "trace-conflict");
        await store.CreateAsync(instance, CancellationToken.None);

        // Wrong expected current state
        var wrongStateResult = await store.UpdateAsync(
            instance with { CurrentState = VKWorkflowState.Completed },
            VKWorkflowState.Processing,
            CancellationToken.None);
        wrongStateResult.IsFailure.Should().BeTrue();
        wrongStateResult.FirstError.Should().Be(VKWorkflowErrors.ConcurrentExecutionConflict);

        // Advance version to 2
        var moved = instance with { CurrentState = VKWorkflowState.Processing };
        (await store.UpdateAsync(moved, VKWorkflowState.Pending, CancellationToken.None)).IsSuccess.Should().BeTrue();

        // Stale version (1 instead of 2)
        var staleVersionResult = await store.UpdateAsync(
            instance with { CurrentState = VKWorkflowState.Completed, Version = 1 },
            VKWorkflowState.Processing,
            CancellationToken.None);
        staleVersionResult.IsFailure.Should().BeTrue();
        staleVersionResult.FirstError.Should().Be(VKWorkflowErrors.ConcurrentExecutionConflict);
    }

    [Fact]
    public async Task UpdateAsync_WithInvalidTransition_ShouldReturnValidationFailure()
    {
        var store = new InMemoryWorkflowStore();
        var instance = CreateInstance(traceId: "trace-invalid-trans");
        await store.CreateAsync(instance, CancellationToken.None);

        // Pending -> Completed is not allowed directly
        var result = await store.UpdateAsync(
            instance with { CurrentState = VKWorkflowState.Completed },
            VKWorkflowState.Pending,
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Workflow.InvalidStateTransition");
    }

    [Fact]
    public async Task GetOrphansAsync_ShouldReturnOnlyExpiredInFlightInstancesOrderedByTimeout()
    {
        var store = new InMemoryWorkflowStore();
        var now = BaseTime.AddMinutes(10);

        var expiredProcessing = CreateInstance(
            traceId: "orphan-1",
            state: VKWorkflowState.Processing,
            nextTimeoutAt: BaseTime.AddMinutes(2));
        var expiredSuspended = CreateInstance(
            traceId: "orphan-2",
            state: VKWorkflowState.Suspended,
            nextTimeoutAt: BaseTime.AddMinutes(1));
        var notExpired = CreateInstance(
            traceId: "active-1",
            state: VKWorkflowState.Processing,
            nextTimeoutAt: BaseTime.AddMinutes(20));
        var completedOld = CreateInstance(
            traceId: "completed-1",
            state: VKWorkflowState.Completed,
            nextTimeoutAt: BaseTime.AddMinutes(1));

        await store.CreateAsync(expiredProcessing, CancellationToken.None);
        await store.CreateAsync(expiredSuspended, CancellationToken.None);
        await store.CreateAsync(notExpired, CancellationToken.None);
        await store.CreateAsync(completedOld, CancellationToken.None);

        var orphans = await store.GetOrphansAsync(now, limit: 10, CancellationToken.None);
        orphans.IsSuccess.Should().BeTrue();
        orphans.Value!.Select(i => i.TraceId).Should().BeEquivalentTo(["orphan-1", "orphan-2"]);
    }

    [Fact]
    public async Task GetSubWorkflowsAsync_ShouldReturnChildrenOrderedByCreatedAt()
    {
        var store = new InMemoryWorkflowStore();
        var parentId = VKWorkflowId.New();

        var childLater = CreateInstance(traceId: "child-2", parentId: parentId, createdAt: BaseTime.AddMinutes(2));
        var childEarlier = CreateInstance(traceId: "child-1", parentId: parentId, createdAt: BaseTime.AddMinutes(1));
        var unrelated = CreateInstance(traceId: "other-1", parentId: VKWorkflowId.New());

        await store.CreateAsync(childLater, CancellationToken.None);
        await store.CreateAsync(childEarlier, CancellationToken.None);
        await store.CreateAsync(unrelated, CancellationToken.None);

        var result = await store.GetSubWorkflowsAsync(parentId, CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        result.Value!.Select(i => i.TraceId).Should().Equal("child-1", "child-2");
    }

    [Fact]
    public async Task QueryAsync_ShouldFilterAndPaginateCorrectly()
    {
        var store = new InMemoryWorkflowStore();
        var parentId = VKWorkflowId.New();

        var m1 = CreateInstance(traceId: "q-1", workflowName: "Pay", state: VKWorkflowState.Completed, definitionVersion: 2, parentId: parentId, correlationId: "corr-A", createdAt: BaseTime.AddMinutes(1));
        var m2 = CreateInstance(traceId: "q-2", workflowName: "Pay", state: VKWorkflowState.Completed, definitionVersion: 2, parentId: parentId, correlationId: "corr-A", createdAt: BaseTime.AddMinutes(3));
        var m3 = CreateInstance(traceId: "q-3", workflowName: "Pay", state: VKWorkflowState.Failed, definitionVersion: 2, parentId: parentId, correlationId: "corr-A", createdAt: BaseTime.AddMinutes(2));
        var m4 = CreateInstance(traceId: "q-4", workflowName: "Ship", state: VKWorkflowState.Completed, definitionVersion: 1, correlationId: "corr-B", createdAt: BaseTime.AddMinutes(4));

        await store.CreateAsync(m1, CancellationToken.None);
        await store.CreateAsync(m2, CancellationToken.None);
        await store.CreateAsync(m3, CancellationToken.None);
        await store.CreateAsync(m4, CancellationToken.None);

        var filter = new VKWorkflowQueryFilter
        {
            WorkflowName = "Pay",
            DefinitionVersion = 2,
            ParentWorkflowId = parentId,
            State = VKWorkflowState.Completed,
            CorrelationId = "corr-A",
            CreatedAfter = BaseTime,
            CreatedBefore = BaseTime.AddMinutes(5),
            Offset = 0,
            Limit = 1
        };

        var result = await store.QueryAsync(filter, CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(1);
        // Ordered descending by CreatedAt
        result.Value[0].TraceId.Should().Be("q-2");
    }

    [Fact]
    public async Task HistoryAndStepLedger_ShouldAppendUpdateAndRetrieveInOrder()
    {
        var store = new InMemoryWorkflowStore();
        var workflowId = VKWorkflowId.New();

        var h2 = new VKWorkflowHistoryEntry
        {
            Id = Guid.NewGuid(),
            WorkflowId = workflowId,
            TraceId = "t-hist",
            FromState = VKWorkflowState.Processing,
            ToState = VKWorkflowState.Completed,
            Trigger = "AfterSuccess",
            Timestamp = BaseTime.AddSeconds(2)
        };
        var h1 = new VKWorkflowHistoryEntry
        {
            Id = Guid.NewGuid(),
            WorkflowId = workflowId,
            TraceId = "t-hist",
            FromState = VKWorkflowState.Pending,
            ToState = VKWorkflowState.Processing,
            Trigger = "Before",
            Timestamp = BaseTime.AddSeconds(1)
        };

        await store.AppendHistoryAsync(h2, CancellationToken.None);
        await store.AppendHistoryAsync(h1, CancellationToken.None);

        var history = await store.GetHistoryAsync(workflowId, CancellationToken.None);
        history.IsSuccess.Should().BeTrue();
        history.Value!.Select(h => h.Trigger).Should().Equal("Before", "AfterSuccess");

        var step1Pending = new VKWorkflowStepLedgerEntry
        {
            Id = Guid.NewGuid(),
            InstanceId = workflowId,
            StepIndex = 1,
            StepName = "ReserveStock",
            Status = VKWorkflowStepStatus.Pending,
            ExecutedAt = BaseTime
        };
        var step1Completed = step1Pending with
        {
            Status = VKWorkflowStepStatus.Completed,
            OutputSnapshotJson = "{\"ok\":true}",
            DurationMs = 15.2
        };
        var step2 = new VKWorkflowStepLedgerEntry
        {
            Id = Guid.NewGuid(),
            InstanceId = workflowId,
            StepIndex = 2,
            StepName = "ChargeCard",
            Status = VKWorkflowStepStatus.Completed,
            ExecutedAt = BaseTime.AddSeconds(1)
        };

        await store.RecordStepAsync(step2, CancellationToken.None);
        await store.RecordStepAsync(step1Pending, CancellationToken.None);
        await store.RecordStepAsync(step1Completed, CancellationToken.None);

        var steps = await store.GetStepsAsync(workflowId, CancellationToken.None);
        steps.IsSuccess.Should().BeTrue();
        steps.Value.Should().HaveCount(2);
        steps.Value[0].StepIndex.Should().Be(1);
        steps.Value[0].Status.Should().Be(VKWorkflowStepStatus.Completed);
        steps.Value[1].StepIndex.Should().Be(2);

        var single = await store.GetStepAsync(workflowId, 1, CancellationToken.None);
        single.IsSuccess.Should().BeTrue();
        single.Value!.OutputSnapshotJson.Should().Be("{\"ok\":true}");

        var missingStep = await store.GetStepAsync(workflowId, 99, CancellationToken.None);
        missingStep.IsFailure.Should().BeTrue();
        missingStep.FirstError.Should().Be(VKWorkflowErrors.NotFound);
    }
}
