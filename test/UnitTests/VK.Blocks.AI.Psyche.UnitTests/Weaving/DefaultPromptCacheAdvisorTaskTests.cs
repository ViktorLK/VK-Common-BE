using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.AI.Psyche.Weaving.Internal;
using VK.Blocks.Core;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.Psyche.UnitTests.Weaving;

public sealed class DefaultPromptCacheAdvisorTaskTests : VKUnitTestBase
{
    private readonly Mock<IVKTokenCounter> _tokenCounterMock = new();
    private readonly Mock<ILogger<DefaultPromptCacheAdvisorTask>> _loggerMock = new();

    public DefaultPromptCacheAdvisorTaskTests()
    {
        _tokenCounterMock
            .Setup(x => x.CountTokens(It.IsAny<string>(), It.IsAny<string?>()))
            .Returns((string text, string? _) => Math.Max(1, text.Length / 4));

        _loggerMock
            .Setup(x => x.IsEnabled(It.IsAny<LogLevel>()))
            .Returns(true);
    }

    private DefaultPromptCacheAdvisorTask CreateSut(VKWeavingOptions? options = null)
        => new(_tokenCounterMock.Object, options ?? new VKWeavingOptions(), _loggerMock.Object);

    private static VKPsycheContext CreateContext(params VKPromptSegment[] segments)
    {
        var context = new VKPsycheContext
        {
            Request = new VKPsycheRequest
            {
                SessionId = new VKSessionId(Guid.NewGuid()),
                UserInput = "hello"
            },
            CorrelationId = "corr-pca-test",
            CreatedAt = DateTimeOffset.UtcNow,
            Services = new Mock<IServiceProvider>().Object
        };
        context.SetSegments(segments);
        return context;
    }

    [Fact]
    public async Task ExecuteAsync_WhenPrefixIsStaticAndDynamicChunksFollow_EmitsNoWarnings()
    {
        var directive = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Directive, TagName = "system_directive" },
            new VKPromptPayload { Content = "You are a helpful assistant.", TokenCount = 120 });

        var persona = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Persona, TagName = "persona" },
            new VKPromptPayload { Content = "Speak concisely.", TokenCount = 80 });

        var ragAfterPersona = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Knowledge, RelativeDepth = VKPromptRelativeDepth.AfterPersona, TagName = "rag_chunks" },
            new VKPromptPayload { Content = "Retrieved fact for this turn.", TokenCount = 50 });

        var timelineVolatile = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Dynamic, TimelineDepth = 1, TagName = "turn_clock" },
            new VKPromptPayload { Content = "Now: {{CurrentTime}}", TokenCount = 10 });

        var context = CreateContext(directive, persona, ragAfterPersona, timelineVolatile);
        var sut = CreateSut();

        using var activity = new Activity("test.weaving.clean");
        activity.Start();
        var result = await sut.ExecuteAsync(context, CancellationToken.None);

        result.Should().BeSuccess();
        context.ResponseBuilder.Metadata.Should().NotContainKey(VKWeavingDiagnosticsConstants.MetadataKeys.CacheWarnings);
        activity.GetTagItem(VKWeavingDiagnosticsConstants.Tags.CacheWarning).Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_AfterReplacementTaskSubstitutesVolatileVariableInDirective_EmitsWarningTagLogAndMetadata()
    {
        var templateEngineMock = new Mock<IVKPromptTemplateEngine>();
        templateEngineMock
            .Setup(x => x.RenderAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string tpl, IDictionary<string, object?> vars, CancellationToken _) =>
            {
                var rendered = tpl;
                foreach (var (k, v) in vars)
                {
                    rendered = rendered.Replace($"{{{{{k}}}}}", v?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
                }

                return VKResult<string>.Success(rendered);
            });

        var options = new VKWeavingOptions();
        var replacementTask = new DefaultPromptReplacementTask(templateEngineMock.Object, _tokenCounterMock.Object, options);
        var advisorTask = CreateSut(options);

        var directive = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Directive, TagName = "system_directive" },
            new VKPromptPayload { Content = "Current time is {{CurrentTime}}. Req={{RequestId}}. Follow rules.", TokenCount = 100 });

        var persona = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Persona, TagName = "persona" },
            new VKPromptPayload { Content = "Detailed static persona definition.", TokenCount = 250 });

        var context = CreateContext(directive, persona);
        context.SetArgs(new VKWeavingArgs
        {
            Replacements = new Dictionary<string, object?>
            {
                ["CurrentTime"] = "2026-12-17T21:00:00Z",
                ["RequestId"] = "req-999"
            }
        });

        using var activity = new Activity("test.weaving.volatile");
        activity.Start();

        var replaceResult = await replacementTask.ExecuteAsync(context, CancellationToken.None);
        replaceResult.Should().BeSuccess();

        // Confirm placeholders are already substituted before PCA runs.
        context.Segments[0].Payload.Content.Should().Contain("2026-12-17T21:00:00Z").And.NotContain("{{CurrentTime}}");

        var advisorResult = await advisorTask.ExecuteAsync(context, CancellationToken.None);

        advisorResult.Should().BeSuccess();
        context.ResponseBuilder.Metadata.Should().ContainKey(VKWeavingDiagnosticsConstants.MetadataKeys.CacheWarnings);

        var warnings = context.ResponseBuilder.Metadata[VKWeavingDiagnosticsConstants.MetadataKeys.CacheWarnings]
            .Should().BeAssignableTo<IReadOnlyList<VKPromptCacheWarning>>().Subject;

        warnings.Should().HaveCount(2);
        warnings.Select(static w => w.VariableName).Should().BeEquivalentTo(["CurrentTime", "RequestId"]);
        warnings.Should().OnlyContain(static w =>
            w.Code == VKPromptCacheWarningCodes.VolatileVariableBeforeStaticPrefix &&
            w.AffectedStaticTokenCount == 350 &&
            w.SegmentTagName == "system_directive");

        activity.GetTagItem(VKWeavingDiagnosticsConstants.Tags.CacheWarning)
            .Should().Be(VKPromptCacheWarningCodes.VolatileVariableBeforeStaticPrefix);
        activity.GetTagItem(VKWeavingDiagnosticsConstants.Tags.CacheWarningCount).Should().Be(2);

        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.Is<EventId>(e => e.Id == VKWeavingDiagnosticsConstants.Logs.CachePrefixWarning),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task ExecuteAsync_WhenRagKnowledgeSegmentPrecedesStaticPersona_EmitsDynamicSegmentWarning()
    {
        var ragBeforePersona = new VKPromptSegment(
            new VKPromptCoordinates
            {
                Tier = VKPromptTierType.Knowledge,
                RelativeDepth = VKPromptRelativeDepth.BeforePersona,
                TagName = "retrieved_knowledge"
            },
            new VKPromptPayload { Content = "Per-turn RAG snippet.", TokenCount = 60 });

        var persona = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Persona, TagName = "persona" },
            new VKPromptPayload { Content = "Long static persona prompt.", TokenCount = 400 });

        var context = CreateContext(ragBeforePersona, persona);
        var sut = CreateSut();

        using var activity = new Activity("test.weaving.rag");
        activity.Start();
        var result = await sut.ExecuteAsync(context, CancellationToken.None);

        result.Should().BeSuccess();
        var warnings = context.ResponseBuilder.Metadata[VKWeavingDiagnosticsConstants.MetadataKeys.CacheWarnings]
            .Should().BeAssignableTo<IReadOnlyList<VKPromptCacheWarning>>().Subject;

        warnings.Should().ContainSingle();
        warnings[0].Code.Should().Be(VKPromptCacheWarningCodes.DynamicSegmentBeforeStaticPrefix);
        warnings[0].SegmentTagName.Should().Be("retrieved_knowledge");
        warnings[0].AffectedStaticTokenCount.Should().Be(400);

        activity.GetTagItem(VKWeavingDiagnosticsConstants.Tags.CacheWarning)
            .Should().Be(VKPromptCacheWarningCodes.DynamicSegmentBeforeStaticPrefix);
    }

    [Fact]
    public async Task ExecuteAsync_WhenAdvisorDisabledViaArgs_SkipsInspectionAndEmitsNoWarnings()
    {
        var ragBeforeDirective = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Knowledge, RelativeDepth = VKPromptRelativeDepth.BeforeDirective },
            new VKPromptPayload { Content = "Dynamic RAG {{CurrentTime}}", TokenCount = 40 });

        var directive = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Directive },
            new VKPromptPayload { Content = "Static directive.", TokenCount = 200 });

        var context = CreateContext(ragBeforeDirective, directive);
        context.SetArgs(new VKWeavingArgs { EnableCacheAdvisor = false });

        var sut = CreateSut(new VKWeavingOptions { EnableCacheAdvisor = true });
        var result = await sut.ExecuteAsync(context, CancellationToken.None);

        result.Should().BeSuccess();
        context.ResponseBuilder.Metadata.Should().NotContainKey(VKWeavingDiagnosticsConstants.MetadataKeys.CacheWarnings);
    }

    [Fact]
    public async Task ExecuteAsync_WithCustomVolatileVariableNames_DetectsUnrenderedCustomPlaceholder()
    {
        var directive = new VKPromptSegment(
            new VKPromptCoordinates { Tier = VKPromptTierType.Directive, TagName = "sys" },
            new VKPromptPayload { Content = "Nonce={{ SessionNonce }}", TokenCount = 90 });

        var context = CreateContext(directive);
        context.SetArgs(new VKWeavingArgs
        {
            VolatileVariableNames = ["SessionNonce"]
        });

        var sut = CreateSut();
        var result = await sut.ExecuteAsync(context, CancellationToken.None);

        result.Should().BeSuccess();
        var warnings = context.ResponseBuilder.Metadata[VKWeavingDiagnosticsConstants.MetadataKeys.CacheWarnings]
            .Should().BeAssignableTo<IReadOnlyList<VKPromptCacheWarning>>().Subject;

        warnings.Should().ContainSingle();
        warnings[0].VariableName.Should().Be("SessionNonce");
        warnings[0].AffectedStaticTokenCount.Should().Be(90);
    }
}
