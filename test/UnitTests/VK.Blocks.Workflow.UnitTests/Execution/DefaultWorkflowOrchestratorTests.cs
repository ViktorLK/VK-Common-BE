using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Resilience;
using VK.Blocks.Testing;
using VK.Blocks.Workflow.Common.Diagnostics.Internal;
using VK.Blocks.Workflow.Compensation.Internal;
using VK.Blocks.Workflow.Execution.Internal;
using VK.Blocks.Workflow.Persistence.Internal;

namespace VK.Blocks.Workflow.UnitTests.Execution;

public sealed class DefaultWorkflowOrchestratorTests : IDisposable
{
    public sealed record OrderContext(string OrderId, string? ApprovalNote = null);
    public sealed record OrderResult(string ConfirmationCode);
    public sealed record ApprovalPayload(string Approver);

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

    private sealed class SequentialGuidGenerator : IVKGuidGenerator
    {
        public Guid Create() => Guid.NewGuid();
    }

    private sealed class ResumableStepHandler : IVKWorkflowStepHandler<OrderContext, OrderResult>, IVKWorkflowResumeHandler<OrderContext, ApprovalPayload>
    {
        public string? CapturedApprover { get; private set; }
        public bool ResumeShouldFail { get; init; }

        public Task<VKResult> OnBeforeAsync(OrderContext context, CancellationToken cancellationToken)
            => Task.FromResult(VKResult.Success());

        public Task<VKResult<OrderResult>> ExecuteExternalAsync(OrderContext context, CancellationToken cancellationToken)
            => Task.FromResult(VKResult.Success(new OrderResult($"CONF-{context.OrderId}-{CapturedApprover}")));

        public Task<VKResult> OnAfterSuccessAsync(OrderContext context, OrderResult result, CancellationToken cancellationToken)
            => Task.FromResult(VKResult.Success());

        public Task<VKResult> OnAfterFailureAsync(OrderContext context, VKError error, CancellationToken cancellationToken)
            => Task.FromResult(VKResult.Success());

        public Task<VKResult> OnResumeAsync(OrderContext context, ApprovalPayload resumePayload, CancellationToken cancellationToken)
        {
            if (ResumeShouldFail)
            {
                return Task.FromResult(VKResult.Failure(VKError.Validation("Approval.Rejected", "Rejected by approver")));
            }

            CapturedApprover = resumePayload.Approver;
            return Task.FromResult(VKResult.Success());
        }
    }

    private readonly InMemoryWorkflowStore _store = new();
    private readonly VKFakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero));
    private readonly DefaultWorkflowMetrics _metrics = new();
    private readonly Mock<IVKWorkflowAlertHandler> _alertHandlerMock = new();
    private readonly Mock<IVKCircuitBreaker> _circuitBreakerMock = new();
    private readonly DefaultWorkflowOrchestrator _orchestrator;

    public DefaultWorkflowOrchestratorTests()
    {
        _circuitBreakerMock.Setup(cb => cb.IsAllowed(It.IsAny<string>())).Returns(true);

        var compExecutor = new DefaultWorkflowCompensationExecutor(
            new VKCompensationOptions { MaxRetries = 1, RetryBaseDelayMs = 1 },
            NullLogger<DefaultWorkflowCompensationExecutor>.Instance,
            TimeProvider.System);

        _orchestrator = new DefaultWorkflowOrchestrator(
            _store,
            new SequentialGuidGenerator(),
            _timeProvider,
            new SimpleJsonSerializer(),
            compExecutor,
            _metrics,
            _alertHandlerMock.Object,
            _circuitBreakerMock.Object,
            new VKWorkflowOptions { DefaultTimeoutThresholdSeconds = 60 },
            NullLogger<DefaultWorkflowOrchestrator>.Instance);
    }

    public void Dispose()
    {
        _metrics.Dispose();
    }

    private static Mock<IVKWorkflowStepHandler<OrderContext, OrderResult>> CreateHappyStepHandler(string confirmation = "OK-1")
    {
        var mock = new Mock<IVKWorkflowStepHandler<OrderContext, OrderResult>>();
        mock.Setup(h => h.OnBeforeAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success());
        mock.Setup(h => h.ExecuteExternalAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new OrderResult(confirmation)));
        mock.Setup(h => h.OnAfterSuccessAsync(It.IsAny<OrderContext>(), It.IsAny<OrderResult>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success());
        mock.Setup(h => h.OnAfterFailureAsync(It.IsAny<OrderContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success());
        return mock;
    }

    [Fact]
    public async Task ExecuteAsync_HappyPath_ShouldCompletePersistResultAndRecordHistory()
    {
        var handler = CreateHappyStepHandler("CONF-100");

        var result = await _orchestrator.ExecuteAsync(
            "OrderCheckout",
            "trace-happy-1",
            new OrderContext("ORD-100"),
            handler.Object,
            correlationId: "corr-100");

        result.IsSuccess.Should().BeTrue();
        result.Value!.ConfirmationCode.Should().Be("CONF-100");

        var stored = await _store.GetByTraceIdAsync("trace-happy-1", "OrderCheckout", CancellationToken.None);
        stored.IsSuccess.Should().BeTrue();
        stored.Value!.CurrentState.Should().Be(VKWorkflowState.Completed);
        stored.Value!.CorrelationId.Should().Be("corr-100");
        stored.Value!.ResultJson.Should().Contain("CONF-100");

        var history = await _store.GetHistoryAsync(stored.Value!.Id, CancellationToken.None);
        history.Value!.Should().HaveCount(2);
        history.Value![0].FromState.Should().Be(VKWorkflowState.Pending);
        history.Value![0].ToState.Should().Be(VKWorkflowState.Processing);
        history.Value![1].FromState.Should().Be(VKWorkflowState.Processing);
        history.Value![1].ToState.Should().Be(VKWorkflowState.Completed);
    }

    [Fact]
    public async Task ExecuteAsync_WithAlreadyCompletedTraceId_ShouldShortCircuitWithCachedResult()
    {
        var handler = CreateHappyStepHandler("CONF-CACHED");

        var first = await _orchestrator.ExecuteAsync("OrderCheckout", "trace-idemp", new OrderContext("ORD-1"), handler.Object);
        first.IsSuccess.Should().BeTrue();

        var second = await _orchestrator.ExecuteAsync("OrderCheckout", "trace-idemp", new OrderContext("ORD-1"), handler.Object);
        second.IsSuccess.Should().BeTrue();
        second.Value!.ConfirmationCode.Should().Be("CONF-CACHED");

        // Handler only invoked once due to idempotent short-circuit
        handler.Verify(h => h.ExecuteExternalAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_WithInProgressTraceId_ShouldRejectWithDuplicateTraceId()
    {
        var existing = new VKWorkflowInstance
        {
            Id = VKWorkflowId.New(),
            TraceId = "trace-inflight",
            WorkflowName = "OrderCheckout",
            CurrentState = VKWorkflowState.Processing,
            CreatedAt = _timeProvider.GetUtcNow(),
            UpdatedAt = _timeProvider.GetUtcNow(),
            NextTimeoutAt = _timeProvider.GetUtcNow().AddMinutes(5)
        };
        await _store.CreateAsync(existing, CancellationToken.None);

        var handler = CreateHappyStepHandler();
        var result = await _orchestrator.ExecuteAsync("OrderCheckout", "trace-inflight", new OrderContext("ORD-2"), handler.Object);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Should().Be(VKWorkflowErrors.DuplicateTraceId);
        handler.Verify(h => h.OnBeforeAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_WhenBeforePhaseFails_ShouldTransitionToFailedAndSkipExternal()
    {
        var handler = CreateHappyStepHandler();
        handler.Setup(h => h.OnBeforeAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure(VKError.Validation("Order.Invalid", "Invalid order")));

        var result = await _orchestrator.ExecuteAsync("OrderCheckout", "trace-before-fail", new OrderContext("ORD-3"), handler.Object);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Order.Invalid");
        handler.Verify(h => h.ExecuteExternalAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()), Times.Never);

        var stored = await _store.GetByTraceIdAsync("trace-before-fail", "OrderCheckout", CancellationToken.None);
        stored.Value!.CurrentState.Should().Be(VKWorkflowState.Failed);
    }

    [Fact]
    public async Task ExecuteAsync_WhenExternalFailsWithTransientError_ShouldRetryAndSucceed()
    {
        var attempts = 0;
        var handler = CreateHappyStepHandler();
        handler.Setup(h => h.ExecuteExternalAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                attempts++;
                if (attempts < 3)
                {
                    return VKResult.Failure<OrderResult>(VKError.Failure("Http.503.Transient", "Service unavailable"));
                }

                return VKResult.Success(new OrderResult("CONF-RETRY-OK"));
            });

        var policy = VKStepResiliencePolicy.Default.WithRetry(new VKStepRetryPolicy
        {
            MaxRetries = 3,
            InitialDelayMs = 0,
            UseJitter = false
        });

        var result = await _orchestrator.ExecuteAsync(
            "OrderCheckout",
            "trace-retry-ok",
            new OrderContext("ORD-4"),
            handler.Object,
            resiliencePolicy: policy);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ConfirmationCode.Should().Be("CONF-RETRY-OK");
        attempts.Should().Be(3);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCircuitBreakerOpen_ShouldFastFailWithoutCallingExternal()
    {
        _circuitBreakerMock.Setup(cb => cb.IsAllowed("payments-api")).Returns(false);
        var handler = CreateHappyStepHandler();
        var policy = VKStepResiliencePolicy.None.WithCircuitBreaker("payments-api");

        var result = await _orchestrator.ExecuteAsync(
            "OrderCheckout",
            "trace-cb-open",
            new OrderContext("ORD-5"),
            handler.Object,
            resiliencePolicy: policy);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Should().Be(VKWorkflowErrors.CircuitBreakerOpen);
        handler.Verify(h => h.ExecuteExternalAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_WhenExternalFailsWithCompensationSuccess_ShouldCompensateAndEndInFailed()
    {
        var handler = CreateHappyStepHandler();
        handler.Setup(h => h.ExecuteExternalAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<OrderResult>(VKError.Failure("Payment.Declined", "Insufficient funds")));

        var compMock = new Mock<IVKWorkflowCompensationHandler<OrderContext>>();
        compMock.Setup(c => c.CompensateAsync(It.IsAny<OrderContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success());

        var result = await _orchestrator.ExecuteAsync(
            "OrderCheckout",
            "trace-comp-ok",
            new OrderContext("ORD-6"),
            handler.Object,
            compensationHandler: compMock.Object,
            resiliencePolicy: VKStepResiliencePolicy.None);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Payment.Declined");

        var stored = await _store.GetByTraceIdAsync("trace-comp-ok", "OrderCheckout", CancellationToken.None);
        stored.Value!.CurrentState.Should().Be(VKWorkflowState.Failed);

        compMock.Verify(c => c.CompensateAsync(It.IsAny<OrderContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()), Times.Once);
        _alertHandlerMock.Verify(
            a => a.OnCompensationFailedAsync(It.IsAny<VKWorkflowInstance>(), It.IsAny<VKError>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCompensationExhaustsRetries_ShouldMarkCompensationFailedAndDispatchAlert()
    {
        var handler = CreateHappyStepHandler();
        handler.Setup(h => h.ExecuteExternalAsync(It.IsAny<OrderContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<OrderResult>(VKError.Failure("Payment.Declined", "Declined")));

        var compMock = new Mock<IVKWorkflowCompensationHandler<OrderContext>>();
        compMock.Setup(c => c.CompensateAsync(It.IsAny<OrderContext>(), It.IsAny<VKError>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure(VKError.Failure("Refund.Failed", "Gateway error")));

        var result = await _orchestrator.ExecuteAsync(
            "OrderCheckout",
            "trace-comp-fail",
            new OrderContext("ORD-7"),
            handler.Object,
            compensationHandler: compMock.Object,
            resiliencePolicy: VKStepResiliencePolicy.None);

        result.IsFailure.Should().BeTrue();

        var stored = await _store.GetByTraceIdAsync("trace-comp-fail", "OrderCheckout", CancellationToken.None);
        stored.Value!.CurrentState.Should().Be(VKWorkflowState.CompensationFailed);
        stored.Value!.LastError.Should().Contain("Declined");

        _alertHandlerMock.Verify(
            a => a.OnCompensationFailedAsync(
                It.Is<VKWorkflowInstance>(i => i.CurrentState == VKWorkflowState.CompensationFailed),
                It.Is<VKError>(e => e.Code == "Payment.Declined"),
                It.Is<VKError>(e => e.Code == VKWorkflowErrors.CompensationFailed.Code),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SuspendAndResumeAsync_WithResumeHandler_ShouldCompleteWorkflow()
    {
        var workflowId = VKWorkflowId.New();
        var serializer = new SimpleJsonSerializer();
        var instance = new VKWorkflowInstance
        {
            Id = workflowId,
            TraceId = "trace-suspend-resume",
            WorkflowName = "ApprovalFlow",
            CurrentState = VKWorkflowState.Processing,
            PayloadJson = serializer.Serialize(new OrderContext("ORD-8")),
            CreatedAt = _timeProvider.GetUtcNow(),
            UpdatedAt = _timeProvider.GetUtcNow(),
            NextTimeoutAt = _timeProvider.GetUtcNow().AddMinutes(5)
        };
        await _store.CreateAsync(instance, CancellationToken.None);

        var suspendResult = await _orchestrator.SuspendAsync(
            workflowId,
            "Waiting for manager approval",
            _timeProvider.GetUtcNow().AddHours(1));
        suspendResult.IsSuccess.Should().BeTrue();

        var suspended = await _store.GetByIdAsync(workflowId, CancellationToken.None);
        suspended.Value!.CurrentState.Should().Be(VKWorkflowState.Suspended);
        suspended.Value!.SuspendReason.Should().Be("Waiting for manager approval");

        var resumeHandler = new ResumableStepHandler();
        var resumeResult = await _orchestrator.ResumeAsync<OrderContext, OrderResult, ApprovalPayload>(
            workflowId,
            new ApprovalPayload("Alice"),
            resumeHandler);

        resumeResult.IsSuccess.Should().BeTrue();
        resumeResult.Value!.ConfirmationCode.Should().Be("CONF-ORD-8-Alice");

        var completed = await _store.GetByIdAsync(workflowId, CancellationToken.None);
        completed.Value!.CurrentState.Should().Be(VKWorkflowState.Completed);
    }

    [Fact]
    public async Task ExecuteSubWorkflowAsync_ShouldRecordParentLineage()
    {
        var parentId = VKWorkflowId.New();
        var handler = CreateHappyStepHandler("CONF-SUB");

        var result = await _orchestrator.ExecuteSubWorkflowAsync(
            parentId,
            "parent-trace-1",
            "ChildInventoryFlow",
            "child-trace-1",
            new OrderContext("ORD-9"),
            handler.Object,
            definitionVersion: 2);

        result.IsSuccess.Should().BeTrue();

        var stored = await _store.GetByTraceIdAsync("child-trace-1", "ChildInventoryFlow", CancellationToken.None);
        stored.Value!.ParentWorkflowId.Should().Be(parentId);
        stored.Value!.ParentTraceId.Should().Be("parent-trace-1");
        stored.Value!.DefinitionVersion.Should().Be(2);
    }
}
