using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.AI.Psyche.Pipeline.Diagnostics.Internal;
using VK.Blocks.AI.Psyche.Pipeline.Internal;
using VK.Blocks.AI.Psyche.UnitTests.Builders;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche.UnitTests.Pipeline;

public sealed class DefaultPsychePipelineStreamingTests
{
    private sealed class DefaultMethodPipeline : IVKPsychePipeline
    {
        public Task<VKResult<VKPsycheResponse>> ExecuteAsync(VKPsycheRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(VKResult.Failure<VKPsycheResponse>(VKAIErrors.ServiceUnavailable));
    }

    private sealed class DefaultMethodExecutor : IVKPsychePipelineExecutor
    {
        public Task<VKResult<VKPsycheResponse>> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(VKResult.Failure<VKPsycheResponse>(VKAIErrors.ServiceUnavailable));
    }

    private sealed class ThrowingDisposeEnumerable : IAsyncEnumerable<VKResult<VKChatStreamingResponse>>
    {
        public IAsyncEnumerator<VKResult<VKChatStreamingResponse>> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            => new ThrowingDisposeEnumerator();

        private sealed class ThrowingDisposeEnumerator : IAsyncEnumerator<VKResult<VKChatStreamingResponse>>
        {
            private bool _yielded;
            public VKResult<VKChatStreamingResponse> Current => VKResult.Success(new VKChatStreamingResponse { Delta = "ok", IsFinal = true });

            public ValueTask<bool> MoveNextAsync()
            {
                if (!_yielded)
                {
                    _yielded = true;
                    return ValueTask.FromResult(true);
                }
                return ValueTask.FromResult(false);
            }

            public ValueTask DisposeAsync() => ValueTask.FromException(new InvalidOperationException("dispose boom"));
        }
    }

    private static ActivityListener StartPipelineActivityListener()
    {
        var sourceName = PipelineDiagnostics.Source.Name;
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == sourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static VKPsycheContext CreateContext(IVKChatEngine? chatEngine = null, bool withBudget = true)
    {
        var services = new ServiceCollection();
        if (chatEngine is not null)
        {
            services.AddSingleton(chatEngine);
        }

        var ctx = new VKPsycheContext
        {
            Request = new VKPsycheRequestBuilder().WithUserInput("hello").Build(),
            CorrelationId = "corr-stream-1",
            CreatedAt = DateTimeOffset.UtcNow,
            Services = services.BuildServiceProvider()
        };

        if (withBudget)
        {
            ctx.TokenBudget = new VKPsycheTokenBudget
            {
                TotalLimit = 8192,
                ReservedResponseTokens = 1024
            };
        }

        return ctx;
    }

    private static Mock<IVKPsychePipelineStage> CreateStage(
        string name,
        VKPipelineSchedule schedule,
        Func<VKPsycheContext, CancellationToken, Task<VKResult>> action)
    {
        var mock = new Mock<IVKPsychePipelineStage>();
        mock.SetupGet(s => s.Name).Returns(name);
        mock.SetupGet(s => s.StageName).Returns(name);
        mock.SetupGet(s => s.TraceName).Returns($"psyche.stage.{name.ToLowerInvariant()}");
        mock.SetupGet(s => s.Schedule).Returns(schedule);
        mock.SetupGet(s => s.IsActive).Returns(true);
        mock.Setup(s => s.ExecuteAsync(It.IsAny<VKPsycheContext>(), It.IsAny<CancellationToken>()))
            .Returns(action);
        return mock;
    }

    private static async IAsyncEnumerable<VKResult<VKChatStreamingResponse>> ToAsyncEnumerable(
        IEnumerable<VKResult<VKChatStreamingResponse>> items,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return item;
        }
    }

    private static async IAsyncEnumerable<VKResult<VKChatStreamingResponse>> ThrowingStream(
        Exception exception,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.Yield();
        ct.ThrowIfCancellationRequested();
        throw exception;
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    [Fact]
    public async Task InterfaceDefaults_ExecuteStreamingAsync_ReturnStreamingNotSupported()
    {
        IVKPsychePipeline pipeline = new DefaultMethodPipeline();
        var pChunks = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in pipeline.ExecuteStreamingAsync(new VKPsycheRequestBuilder().Build()))
        {
            pChunks.Add(c);
        }
        pChunks.Should().ContainSingle().Which.FirstError.Code.Should().Be(VKPipelineErrors.StreamingNotSupported.Code);

        IVKPsychePipelineExecutor executor = new DefaultMethodExecutor();
        var eChunks = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in executor.ExecuteStreamingAsync(CreateContext()))
        {
            eChunks.Add(c);
        }
        eChunks.Should().ContainSingle().Which.FirstError.Code.Should().Be(VKPipelineErrors.StreamingNotSupported.Code);
    }

    [Fact]
    public async Task DefaultPsychePipeline_ExecuteAsync_FailureAndExplicitCorrelationId()
    {
        var execMock = new Mock<IVKPsychePipelineExecutor>();
        var guidMock = new Mock<IVKGuidGenerator>();
        execMock.Setup(e => e.ExecuteAsync(It.IsAny<VKPsycheContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKPsycheResponse>(VKAIErrors.ServiceUnavailable));

        var pipeline = new DefaultPsychePipeline(
            execMock.Object,
            guidMock.Object,
            TimeProvider.System,
            NullLogger<DefaultPsychePipeline>.Instance,
            new ServiceCollection().BuildServiceProvider());

        var explicitTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var req = new VKPsycheRequestBuilder()
            .WithUserInput("hi")
            .Build() with
        {
            CorrelationId = "explicit-corr",
            CreatedAt = explicitTime
        };

        var res = await pipeline.ExecuteAsync(req);

        res.IsFailure.Should().BeTrue();
        res.FirstError.Code.Should().Be(VKAIErrors.ServiceUnavailable.Code);
        guidMock.Verify(g => g.Create(), Times.Never);
    }

    [Fact]
    public async Task DefaultPsychePipeline_ExecuteStreamingAsync_HandlesSuccessAndFailureChunks()
    {
        var execMock = new Mock<IVKPsychePipelineExecutor>();
        var guidMock = new Mock<IVKGuidGenerator>();
        guidMock.Setup(g => g.Create()).Returns(Guid.NewGuid());

        static async IAsyncEnumerable<VKResult<VKPsycheStreamingChunk>> SuccessChunks()
        {
            await Task.Yield();
            yield return VKResult.Success(new VKPsycheStreamingChunk { Delta = "Hello " });
            yield return VKResult.Success(new VKPsycheStreamingChunk { Delta = string.Empty, IsFinal = true });
        }

        static async IAsyncEnumerable<VKResult<VKPsycheStreamingChunk>> FailingChunks()
        {
            await Task.Yield();
            yield return VKResult.Failure<VKPsycheStreamingChunk>(VKAIErrors.ServiceUnavailable);
        }

        var pipeline = new DefaultPsychePipeline(
            execMock.Object,
            guidMock.Object,
            TimeProvider.System,
            NullLogger<DefaultPsychePipeline>.Instance,
            new ServiceCollection().BuildServiceProvider());

        execMock.Setup(e => e.ExecuteStreamingAsync(It.IsAny<VKPsycheContext>(), It.IsAny<CancellationToken>()))
            .Returns(SuccessChunks());

        var okList = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in pipeline.ExecuteStreamingAsync(new VKPsycheRequestBuilder().WithUserInput("hi").Build()))
        {
            okList.Add(c);
        }
        okList.Should().HaveCount(2);
        okList.All(x => x.IsSuccess).Should().BeTrue();

        execMock.Setup(e => e.ExecuteStreamingAsync(It.IsAny<VKPsycheContext>(), It.IsAny<CancellationToken>()))
            .Returns(FailingChunks());

        var failList = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in pipeline.ExecuteStreamingAsync(new VKPsycheRequestBuilder().WithUserInput("hi").Build() with { CorrelationId = "c2" }))
        {
            failList.Add(c);
        }
        failList.Should().ContainSingle().Which.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Executor_ExecuteStreamingAsync_HappyPath_StreamsDeltasReasoningUsageAndFinalResponse()
    {
        using var listener = StartPipelineActivityListener();

        var afterExecuted = false;
        var beforeStage = CreateStage("Before", VKPsychePipelineScheduler.Before.PsycheWeaving, (ctx, _) =>
        {
            ctx.ResponseBuilder.TotalEstimatedTokens = 120;
            ctx.ResponseBuilder.Messages.Add(VKChatMessage.FromText(VKChatRole.User, "hello"));
            return Task.FromResult(VKResult.Success());
        });
        var afterStage = CreateStage("After", VKPsychePipelineScheduler.After.PsycheEchoSave, (_, _) =>
        {
            afterExecuted = true;
            return Task.FromResult(VKResult.Success());
        });

        var chatEngine = new Mock<IVKChatEngine>();
        VKChatArgs? capturedArgs = null;
        var metadata = new Dictionary<string, object?> { ["provider"] = "mock" };
        var usage = new VKAITokenUsage { InputTokens = 100, OutputTokens = 50 };

        chatEngine.Setup(c => c.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<VKChatMessage>, VKChatArgs?, CancellationToken>((_, a, _) => capturedArgs = a)
            .Returns(ToAsyncEnumerable([
                VKResult.Success(new VKChatStreamingResponse { Delta = "Hi ", ReasoningDelta = "thinking...", ModelId = "gpt-5" }),
                VKResult.Success(new VKChatStreamingResponse { Delta = "there!", IsFinal = true, Usage = usage, Metadata = metadata })
            ]));

        var executor = new DefaultPsychePipelineExecutor(
            [beforeStage.Object, afterStage.Object],
            [],
            TimeProvider.System,
            NullLogger<DefaultPsychePipelineExecutor>.Instance);

        var ctx = CreateContext(chatEngine.Object, withBudget: true);
        var chunks = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var chunk in executor.ExecuteStreamingAsync(ctx))
        {
            chunks.Add(chunk);
        }

        afterExecuted.Should().BeTrue();
        capturedArgs!.EstimatedContextTokens.Should().Be(120);
        chunks.Should().HaveCount(3);
        chunks[0].Value!.Delta.Should().Be("Hi ");
        chunks[0].Value!.ReasoningDelta.Should().Be("thinking...");
        chunks[0].Value!.IsFinal.Should().BeFalse();
        chunks[1].Value!.Delta.Should().Be("there!");
        chunks[1].Value!.IsFinal.Should().BeFalse();
        chunks[2].Value!.IsFinal.Should().BeTrue();
        chunks[2].Value!.Usage.Should().Be(usage);
        chunks[2].Value!.Metadata.Should().BeSameAs(metadata);
        chunks[2].Value!.ModelId.Should().Be("gpt-5");
        chunks[2].Value!.FinalResponse!.ChatResponse!.Message.Content.Should().Be("Hi there!");
    }

    [Fact]
    public async Task Executor_ExecuteStreamingAsync_CoversBeforeFailureAbortCompleteStructuredAndMissingEngine()
    {
        using var listener = StartPipelineActivityListener();

        // 1. Before stage failure
        var failBefore = CreateStage("FailBefore", VKPsychePipelineScheduler.Before.PsycheWeaving, (_, _) =>
            Task.FromResult(VKResult.Failure(VKAIErrors.ServiceUnavailable)));
        var exec1 = new DefaultPsychePipelineExecutor([failBefore.Object], [], TimeProvider.System, NullLogger<DefaultPsychePipelineExecutor>.Instance);
        var r1 = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in exec1.ExecuteStreamingAsync(CreateContext())) r1.Add(c);
        r1.Should().ContainSingle().Which.FirstError.Code.Should().Be(VKAIErrors.ServiceUnavailable.Code);

        // 2. Before stage aborts
        var abortBefore = CreateStage("AbortBefore", VKPsychePipelineScheduler.Before.PsycheWeaving, (ctx, _) =>
        {
            ctx.Abort();
            return Task.FromResult(VKResult.Success());
        });
        var exec2 = new DefaultPsychePipelineExecutor([abortBefore.Object], [], TimeProvider.System, NullLogger<DefaultPsychePipelineExecutor>.Instance);
        var r2 = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in exec2.ExecuteStreamingAsync(CreateContext())) r2.Add(c);
        r2.Should().ContainSingle().Which.FirstError.Code.Should().Be(VKPipelineErrors.Aborted.Code);

        // 3. Before stage completes early
        var completeBefore = CreateStage("CompleteBefore", VKPsychePipelineScheduler.Before.PsycheWeaving, (ctx, _) =>
        {
            ctx.Complete();
            return Task.FromResult(VKResult.Success());
        });
        var exec3 = new DefaultPsychePipelineExecutor([completeBefore.Object], [], TimeProvider.System, NullLogger<DefaultPsychePipelineExecutor>.Instance);
        var r3 = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in exec3.ExecuteStreamingAsync(CreateContext())) r3.Add(c);
        r3.Should().ContainSingle().Which.Value!.IsFinal.Should().BeTrue();
        r3[0].Value!.FinalResponse.Should().NotBeNull();

        // 4. StructuredOutputRequest not supported in streaming
        var exec4 = new DefaultPsychePipelineExecutor([], [], TimeProvider.System, NullLogger<DefaultPsychePipelineExecutor>.Instance);
        var ctxStructured = CreateContext();
        ctxStructured.SetArgs(VKStructuredOutputRequest.ForType<string>());
        var r4 = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in exec4.ExecuteStreamingAsync(ctxStructured)) r4.Add(c);
        r4.Should().ContainSingle().Which.FirstError.Code.Should().Be(VKPipelineErrors.StreamingStructuredOutputNotSupported.Code);

        // 5. Missing IVKChatEngine
        var r5 = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in exec4.ExecuteStreamingAsync(CreateContext(chatEngine: null, withBudget: false))) r5.Add(c);
        r5.Should().ContainSingle().Which.FirstError.Code.Should().Be(VKPipelineErrors.ChatEngineNotFound.Code);
    }

    [Fact]
    public async Task Executor_ExecuteStreamingAsync_CoversStreamFailureExceptionCancellationDisposeAndAfterFailure()
    {
        using var listener = StartPipelineActivityListener();

        // 1. Stream yields failure item
        var chat1 = new Mock<IVKChatEngine>();
        chat1.Setup(c => c.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable([VKResult.Failure<VKChatStreamingResponse>(VKAIErrors.ServiceUnavailable)]));
        var exec = new DefaultPsychePipelineExecutor([], [], TimeProvider.System, NullLogger<DefaultPsychePipelineExecutor>.Instance);
        var r1 = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in exec.ExecuteStreamingAsync(CreateContext(chat1.Object))) r1.Add(c);
        r1.Should().ContainSingle().Which.FirstError.Code.Should().Be(VKAIErrors.ServiceUnavailable.Code);

        // 2. Stream throws general exception
        var chat2 = new Mock<IVKChatEngine>();
        chat2.Setup(c => c.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()))
            .Returns(ThrowingStream(new InvalidOperationException("stream broke")));
        var r2 = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in exec.ExecuteStreamingAsync(CreateContext(chat2.Object))) r2.Add(c);
        r2.Should().ContainSingle().Which.FirstError.Code.Should().Be("AI.Psyche.Pipeline.StreamingFailed");

        // 3. Stream throws OperationCanceledException -> rethrown
        var chat3 = new Mock<IVKChatEngine>();
        chat3.Setup(c => c.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()))
            .Returns(ThrowingStream(new OperationCanceledException()));
        await FluentActions.Invoking(async () =>
        {
            await foreach (var _ in exec.ExecuteStreamingAsync(CreateContext(chat3.Object))) { }
        }).Should().ThrowAsync<OperationCanceledException>();

        // 4. Enumerator throws on DisposeAsync -> suppressed
        var chat4 = new Mock<IVKChatEngine>();
        chat4.Setup(c => c.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()))
            .Returns(new ThrowingDisposeEnumerable());
        var r4 = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in exec.ExecuteStreamingAsync(CreateContext(chat4.Object))) r4.Add(c);
        r4.Last().IsSuccess.Should().BeTrue();
        r4.Last().Value!.IsFinal.Should().BeTrue();

        // 5. After stage fails
        var chat5 = new Mock<IVKChatEngine>();
        chat5.Setup(c => c.SendStreamingAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()))
            .Returns(ToAsyncEnumerable([VKResult.Success(new VKChatStreamingResponse { Delta = "", IsFinal = true })]));
        var failAfter = CreateStage("FailAfter", VKPsychePipelineScheduler.After.PsycheEchoSave, (_, _) =>
            Task.FromResult(VKResult.Failure(VKAIErrors.ServiceUnavailable)));
        var execAfterFail = new DefaultPsychePipelineExecutor([failAfter.Object], [], TimeProvider.System, NullLogger<DefaultPsychePipelineExecutor>.Instance);
        var r5 = new List<VKResult<VKPsycheStreamingChunk>>();
        await foreach (var c in execAfterFail.ExecuteStreamingAsync(CreateContext(chat5.Object))) r5.Add(c);
        r5.Should().ContainSingle().Which.FirstError.Code.Should().Be(VKAIErrors.ServiceUnavailable.Code);
    }

    [Fact]
    public async Task Executor_ExecuteAsync_CoversActivityTelemetryFinishReasonStageAndChatExceptions()
    {
        using var listener = StartPipelineActivityListener();

        // 1. Happy path with activity, budget, finish reason, usage, estimated tokens
        var chat = new Mock<IVKChatEngine>();
        chat.Setup(c => c.SendAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKChatResponse
            {
                Message = VKChatMessage.FromText(VKChatRole.Assistant, "done"),
                Usage = new VKAITokenUsage { InputTokens = 40, OutputTokens = 20 },
                FinishReason = "stop"
            }));

        var exec = new DefaultPsychePipelineExecutor([], [], TimeProvider.System, NullLogger<DefaultPsychePipelineExecutor>.Instance);
        var ctx = CreateContext(chat.Object, withBudget: true);
        ctx.ResponseBuilder.TotalEstimatedTokens = 40;
        var res = await exec.ExecuteAsync(ctx);
        res.IsSuccess.Should().BeTrue();

        // 2. ChatEngine throws -> records failed LLM invocation and rethrows
        chat.Setup(c => c.SendAsync(It.IsAny<IEnumerable<VKChatMessage>>(), It.IsAny<VKChatArgs?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("llm crash"));
        await FluentActions.Invoking(() => exec.ExecuteAsync(CreateContext(chat.Object)))
            .Should().ThrowAsync<InvalidOperationException>();

        // 3. Stage throws -> records error activity and rethrows
        var boomStage = CreateStage("Boom", VKPsychePipelineScheduler.Before.PsycheWeaving, (_, _) =>
            throw new InvalidOperationException("stage boom"));
        var execBoom = new DefaultPsychePipelineExecutor([boomStage.Object], [], TimeProvider.System, NullLogger<DefaultPsychePipelineExecutor>.Instance);
        await FluentActions.Invoking(() => execBoom.ExecuteAsync(CreateContext()))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public void VKPsycheEvictedState_TracksSegmentsAndEchoesAndGuardsNull()
    {
        var state = new VKPsycheEvictedState();
        var seg = new VKPromptSegment();
        var echo = new VKEchoFragment { Role = VKChatRole.User, Content = "old msg", TurnIndex = 0 };

        state.Add(seg);
        state.Add(echo);

        state.EvictedSegments.Should().ContainSingle().Which.Should().Be(seg);
        state.Evicted.Should().ContainSingle().Which.Should().Be(seg);
        state.EvictedEchoes.Should().ContainSingle().Which.Should().Be(echo);
        state.TotalEvictedCount.Should().Be(2);

        FluentActions.Invoking(() => state.Add((VKPromptSegment)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => state.Add((VKEchoFragment)null!)).Should().Throw<ArgumentNullException>();
    }
}
