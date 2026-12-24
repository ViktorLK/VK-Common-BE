using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche.Weaving.Internal;

/// <summary>
/// Weaving pipeline task that derives sparse temporal marker segments from immutable message timestamps
/// after history truncation (<see cref="VKWeavingTaskOrder.Truncate"/>) and before final tapestry assembly.
/// Follows AP.01 and CS.01.
/// </summary>
internal sealed class DefaultTemporalMarkerWeavingTask : IVKWeavingPipelineTask
{
    private const int MarkerDepthPriority = 999;

    private readonly IVKTemporalMarkerStrategy _strategy;
    private readonly IVKTokenCounter _tokenCounter;
    private readonly VKWeavingOptions _options;

    public DefaultTemporalMarkerWeavingTask(
        IVKTemporalMarkerStrategy strategy,
        IVKTokenCounter tokenCounter,
        VKWeavingOptions options)
    {
        _strategy = VKGuard.NotNull(strategy);
        _tokenCounter = VKGuard.NotNull(tokenCounter);
        _options = VKGuard.NotNull(options);
    }

    public VKPipelineSchedule Schedule => new(VKWeavingTaskOrder.TemporalMarkers);

    public Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var effectiveOptions = context.Args<VKWeavingArgs>().Merge(_options);
        if (!effectiveOptions.EnableTemporalMarkers)
        {
            return Task.FromResult(VKResult.Success());
        }

        var echoes = context.Echoes
            .OrderBy(static e => e.TurnIndex)
            .ToList();

        bool hasUserInput = !string.IsNullOrWhiteSpace(context.EffectiveUserInput);
        int msgCount = echoes.Count + (hasUserInput ? 1 : 0);
        if (msgCount == 0)
        {
            return Task.FromResult(VKResult.Success());
        }

        DateTimeOffset? previousTimestamp = null;

        for (int b = 0; b < msgCount; b++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            DateTimeOffset? currentTimestamp = b < echoes.Count
                ? echoes[b].CreatedAt
                : context.UserEchoTrace?.CreatedAt ?? context.CreatedAt;

            if (currentTimestamp is not { } currentTs)
            {
                continue;
            }

            var markerText = _strategy.FormatMarker(previousTimestamp, currentTs, effectiveOptions, context);
            previousTimestamp = currentTs;

            if (string.IsNullOrWhiteSpace(markerText))
            {
                continue;
            }

            // In DefaultTapestryWeavingTask, slot (msgCount - b) renders immediately before baseMessages[b]:
            // b = 0 -> slot msgCount (before oldest echo)
            // b = 1 .. msgCount-2 -> between echoes
            // b = msgCount-1 (UserInput) -> slot 1 (between last echo and UserInput)
            int timelineDepth = msgCount - b;
            int tokenCount = _tokenCounter.CountTokens(markerText);

            var coordinates = new VKPromptCoordinates
            {
                Role = VKChatRole.System,
                TimelineDepth = timelineDepth,
                DepthPriority = MarkerDepthPriority
            };

            context.AddSegment(coordinates.ToSegment(markerText, tokenCount));
        }

        return Task.FromResult(VKResult.Success());
    }
}
