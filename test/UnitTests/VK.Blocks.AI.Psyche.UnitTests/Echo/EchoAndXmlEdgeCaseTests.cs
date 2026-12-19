using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.AI.Psyche.Echo.Internal;
using VK.Blocks.AI.Psyche.UnitTests.Builders;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche.UnitTests.Echo;

public sealed class EchoAndXmlEdgeCaseTests
{
    private static VKEchoTrace MakeTrace(VKSessionId sessionId, VKChatRole role, string content, int tokens = 10, int offsetSec = 0) =>
        new()
        {
            SessionId = sessionId,
            Id = new VKEchoId(Guid.NewGuid()),
            Role = role,
            Content = content,
            TokenCount = tokens,
            CreatedAt = DateTimeOffset.UtcNow.AddSeconds(offsetSec)
        };

    private static VKPsycheContext MakeContext(VKSessionId sessionId, string userInput = "hi", int? totalLimit = 1000, int reserved = 100)
    {
        var ctx = new VKPsycheContext
        {
            Request = new VKPsycheRequestBuilder()
                .WithSessionId(sessionId)
                .WithUserInput(userInput)
                .Build(),
            CorrelationId = "corr-echo",
            CreatedAt = DateTimeOffset.UtcNow,
            Services = new ServiceCollection().BuildServiceProvider()
        };
        ctx.SetState(new VKSessionThreadBuilder().WithId(sessionId).WithMode(VKSessionMode.Isolated).Build());
        if (totalLimit.HasValue)
        {
            ctx.TokenBudget = new VKPsycheTokenBudget
            {
                TotalLimit = totalLimit,
                ReservedResponseTokens = reserved
            };
        }
        return ctx;
    }

    [Fact]
    public async Task InMemoryEchoStore_CoversEmptyLookupsSaveDeleteAndBoundedEviction()
    {
        var store = new InMemoryEchoStore(new VKEchoOptions
        {
            MaxInMemorySessions = 2,
            MaxInMemoryTracesPerSession = 2
        });

        var missingSession = new VKSessionId(Guid.NewGuid());
        (await store.GetMetadataAsync(missingSession)).Value.Should().BeEmpty();
        (await store.GetTracesByIdsAsync([])).Value.Should().BeEmpty();
        (await store.GetTracesByIdsAsync([new VKEchoId(Guid.NewGuid())])).Value.Should().BeEmpty();

        var s1 = new VKSessionId(Guid.NewGuid());
        var t1 = MakeTrace(s1, VKChatRole.User, "m1", 5, 1);
        var t2 = MakeTrace(s1, VKChatRole.Assistant, "m2", 5, 2);
        var t3 = MakeTrace(s1, VKChatRole.User, "m3", 5, 3);

        // SaveHistoryAsync (single) + per-session eviction (> 2)
        (await store.SaveHistoryAsync(t1)).IsSuccess.Should().BeTrue();
        (await store.SaveHistoryAsync(t2)).IsSuccess.Should().BeTrue();
        (await store.SaveHistoryAsync(t3)).IsSuccess.Should().BeTrue();
        (await store.GetMetadataAsync(s1)).Value.Should().HaveCount(2);

        // Seed batch with eviction (> 2)
        var s2 = new VKSessionId(Guid.NewGuid());
        store.Seed(s2, [
            MakeTrace(s2, VKChatRole.User, "b1", 5, 1),
            MakeTrace(s2, VKChatRole.Assistant, "b2", 5, 2),
            MakeTrace(s2, VKChatRole.User, "b3", 5, 3)
        ]);
        (await store.GetMetadataAsync(s2)).Value.Should().HaveCount(2);

        // 3rd session triggers oldest session eviction (s1 evicted)
        var s3 = new VKSessionId(Guid.NewGuid());
        await store.SaveHistoryAsync(MakeTrace(s3, VKChatRole.User, "c1", 5, 1));
        (await store.GetMetadataAsync(s1)).Value.Should().BeEmpty();

        // DeleteBySessionAsync
        (await store.DeleteBySessionAsync(s3)).IsSuccess.Should().BeTrue();
        (await store.GetMetadataAsync(s3)).Value.Should().BeEmpty();
    }

    [Fact]
    public async Task DefaultEchoExtractStage_CoversMetadataPropsEmptyMessagePruneAndTraceFetchFailure()
    {
        var store = new Mock<IVKEchoStore>();
        var sessionRepo = new Mock<IVKPsycheSessionRepository>();
        var renderer = new Mock<IVKEchoRenderer>();
        var factory = new Mock<IVKPsycheModelFactory>();
        var tokenCounter = new Mock<IVKTokenCounter>();
        tokenCounter.Setup(c => c.CountTokens(It.IsAny<string>())).Returns(5);
        factory.Setup(f => f.CreateEcho(It.IsAny<VKSessionId>(), It.IsAny<VKChatRole>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<DateTimeOffset?>()))
            .Returns((VKSessionId sid, VKChatRole r, string c, int tok, DateTimeOffset? _) => MakeTrace(sid, r, c, tok));

        var options = new VKEchoOptions
        {
            Enabled = true,
            PruneUnit = VKEchoPruneUnit.Message,
            TokenBudgetRatio = 0.25,
            MaxTokens = 100
        };

        var stage = new DefaultEchoExtractStage(
            store.Object,
            sessionRepo.Object,
            renderer.Object,
            factory.Object,
            tokenCounter.Object,
            options,
            NullLogger<DefaultEchoExtractStage>.Instance);

        stage.IsActive.Should().BeTrue();
        stage.TraceName.Should().Be("psyche.stage.echo_extract");
        stage.StageName.Should().Be("EchoExtract");

        var sid = new VKSessionId(Guid.NewGuid());
        // 1. Empty metadata -> returns Success immediately
        store.Setup(s => s.GetMetadataAsync(sid, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyCollection<VKEchoMetadata>>([]));
        (await stage.ExecuteAsync(MakeContext(sid))).IsSuccess.Should().BeTrue();

        // 2. Message-mode pruning with dynamic budget cap (TotalLimit=200 * 0.25 = 50) -> drops oldest over budget
        var id1 = new VKEchoId(Guid.NewGuid());
        var id2 = new VKEchoId(Guid.NewGuid());
        var id3 = new VKEchoId(Guid.NewGuid());
        store.Setup(s => s.GetMetadataAsync(sid, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success<IReadOnlyCollection<VKEchoMetadata>>([
                new VKEchoMetadata { Id = id1, SessionId = sid, Role = VKChatRole.User, TokenCount = 40, CreatedAt = DateTimeOffset.UtcNow.AddSeconds(-30) },
                new VKEchoMetadata { Id = id2, SessionId = sid, Role = VKChatRole.Assistant, TokenCount = 20, CreatedAt = DateTimeOffset.UtcNow.AddSeconds(-20) },
                new VKEchoMetadata { Id = id3, SessionId = sid, Role = VKChatRole.User, TokenCount = 25, CreatedAt = DateTimeOffset.UtcNow.AddSeconds(-10) }
            ]));

        // Phase 2 returns failure -> propagated
        store.Setup(s => s.GetTracesByIdsAsync(It.IsAny<IReadOnlyCollection<VKEchoId>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<IReadOnlyCollection<VKEchoTrace>>(VKAIErrors.ServiceUnavailable));

        var failRes = await stage.ExecuteAsync(MakeContext(sid, totalLimit: 200, reserved: 20));
        failRes.IsFailure.Should().BeTrue();
        failRes.FirstError.Code.Should().Be(VKAIErrors.ServiceUnavailable.Code);
    }

    [Fact]
    public async Task DefaultEchoTruncateTask_CoversScheduleEmptySegmentsAndMinRetainedBudgetExceeded()
    {
        var tokenCounter = new Mock<IVKTokenCounter>();
        tokenCounter.Setup(c => c.CountTokens(It.IsAny<string>())).Returns(30);

        var options = new VKEchoOptions
        {
            MinRetainedTurns = 2,
            PruneUnit = VKEchoPruneUnit.Turn
        };
        var task = new DefaultEchoTruncateTask(
            tokenCounter.Object,
            options,
            NullLogger<DefaultEchoTruncateTask>.Instance);

        task.Schedule.Order.Should().Be(VKWeavingTaskOrder.Truncate);

        var sid = new VKSessionId(Guid.NewGuid());
        // 1. Empty echoes -> returns Success
        (await task.ExecuteAsync(MakeContext(sid))).IsSuccess.Should().BeTrue();

        // 2. Non-history segments (both precounted and uncounted) + MinRetainedTurns exceeds available budget
        var ctx = MakeContext(sid, userInput: "hello", totalLimit: 100, reserved: 20); // available = 80
        ctx.AddSegment(new VKPromptSegment(
            new VKPromptCoordinates(),
            new VKPromptPayload { Content = "precounted", TokenCount = 40 }));
        ctx.AddSegment(new VKPromptSegment(
            new VKPromptCoordinates(),
            new VKPromptPayload { Content = "counted-by-counter", TokenCount = 0 }));
        ctx.AddEcho(new VKEchoFragment { Role = VKChatRole.User, Content = "u1", TurnIndex = 0, TokenCount = 25 });
        ctx.AddEcho(new VKEchoFragment { Role = VKChatRole.Assistant, Content = "a1", TurnIndex = 0, TokenCount = 25 });
        ctx.AddEcho(new VKEchoFragment { Role = VKChatRole.User, Content = "u2", TurnIndex = 1, TokenCount = 25 });

        var exceeded = await task.ExecuteAsync(ctx);
        exceeded.IsFailure.Should().BeTrue();
        exceeded.FirstError.Code.Should().Contain("ContextBudgetExceeded");

        // 3. Fewer user turns than MinRetainedTurns (1 < 2) -> requiredStartIndex = 0, fits in large budget
        var ctxFits = MakeContext(sid, userInput: "hello", totalLimit: 500, reserved: 50);
        ctxFits.AddEcho(new VKEchoFragment { Role = VKChatRole.User, Content = "only-turn", TurnIndex = 0, TokenCount = 10 });
        (await task.ExecuteAsync(ctxFits)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void VKPromptXmlBuilder_CoversNestedTagsMalformedUnclosedAndEmptyInputs()
    {
        // Empty / whitespace
        VKPromptXmlBuilder.Wrap("persona", "   ").Should().BeEmpty();
        VKPromptXmlBuilder.Wrap("knowledge", ["  ", ""]).Should().BeEmpty();
        VKPromptXmlBuilder.Unwrap("persona", "   ").Should().BeEmpty();

        // Nested same-name tag inside already-wrapped content
        var nested = "<persona>outer <persona>inner</persona> tail</persona>";
        var wrappedNested = VKPromptXmlBuilder.Wrap("persona", nested);
        wrappedNested.Should().Contain("outer <persona>inner</persona> tail");
        VKPromptXmlBuilder.Unwrap("persona", nested).Should().Be("outer <persona>inner</persona> tail");

        // Malformed / unclosed / partial-prefix tags -> treated as raw text and wrapped
        var unclosed = "<persona>missing close";
        VKPromptXmlBuilder.Wrap("persona", unclosed).Should().StartWith("<persona>").And.EndWith("</persona>");

        var prefixOnly = "<persona";
        VKPromptXmlBuilder.Wrap("persona", prefixOnly).Should().StartWith("<persona>").And.EndWith("</persona>");

        var differentTag = "<persona_extra>text</persona_extra>";
        VKPromptXmlBuilder.Wrap("persona", differentTag).Should().StartWith("<persona>").And.EndWith("</persona>");

        var noClosingAngle = "<persona attr='x'";
        VKPromptXmlBuilder.Wrap("persona", noClosingAngle).Should().StartWith("<persona>").And.EndWith("</persona>");

        // Multi-block wrapping with multiple non-empty blocks
        var multi = VKPromptXmlBuilder.Wrap("knowledge", ["fact 1", "fact 2"]);
        multi.Should().Contain("fact 1").And.Contain("fact 2");
    }
}
