using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Situation.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Situation.Internal;

/// <summary>
/// Early pipeline stage in Psyche orchestration that grounds the conversation
/// in situational presence (temporal, channel, and environmental facts) prior to intent triage.
/// Mirrors DefaultProfileStage architecture.
/// Follows AP.01 (sealed class default), AP.07, CS.01, CS.03, CS.06, and OR.01.
/// </summary>
[VKTrace("afferent.stage.situation")]
internal sealed class DefaultSituationStage : IVKPsychePipelineStage // [AP.01] sealed
{
    private readonly VKSituationOptions _options;
    private readonly IVKSituationRepository _situationRepository;
    private readonly IVKSituationRenderer _situationRenderer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DefaultSituationStage> _logger;

    public DefaultSituationStage(
        VKSituationOptions options,
        IVKSituationRepository situationRepository,
        IVKSituationRenderer situationRenderer,
        ILogger<DefaultSituationStage> logger,
        TimeProvider? timeProvider = null)
    {
        _options = VKGuard.NotNull(options); // [AP.01]
        _situationRepository = VKGuard.NotNull(situationRepository); // [AP.01]
        _situationRenderer = VKGuard.NotNull(situationRenderer); // [AP.01]
        _logger = VKGuard.NotNull(logger); // [AP.01]
        _timeProvider = timeProvider ?? TimeProvider.System; // [CS.06]
    }

    public VKPipelineSchedule Schedule => new(VKPsychePipelineScheduler.Before.PsycheProfile.Order + 20, false, null, VKPipelinePhase.Before);
    public bool IsActive => _options.Enabled;
    public string TraceName => "afferent.stage.situation";
    public string StageName => "Situation";

    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context); // [AP.01]

        var situationArgs = context.Args<VKSituationArgs>();
        var isEnabled = situationArgs?.Enabled ?? _options.Enabled;
        if (!isEnabled)
        {
            return VKResult.Success(); // [CS.01]
        }

        // 1. Resolve SituationId from request extension identifier
        var situationId = context.Id<VKSituationId>();
        if (!situationId.HasValue || situationId.Value.IsEmpty)
        {
            // Unconfigured situation: gracefully skip prompt injection without error
            return VKResult.Success(); // [CS.01]
        }

        // 2. Query repository for the configured situation aggregate root
        var findResult = await _situationRepository.FindByIdAsync(situationId.Value, cancellationToken).ConfigureAwait(false); // [CS.03]
        if (findResult.IsFailure)
        {
            _logger.SituationCaptureFailed(new InvalidOperationException(findResult.FirstError.Description), situationId.Value);
            return VKResult.Failure(findResult.Errors); // [CS.01]
        }

        var presence = findResult.Value;
        if (presence is null)
        {
            return VKResult.Success();
        }

        // 3. Evaluate turn state in-memory (now, telemetry, lastActivity)
        var session = context.State<VKSessionThread>();
        DateTimeOffset? lastActivity = session?.TurnCount > 0 ? session.LastActivityAt : null;
        var telemetry = context.Args<VKSituationTelemetry>();

        var now = _timeProvider.GetUtcNow(); // [CS.06]
        presence.EvaluateTurn(
            now: now,
            telemetry: telemetry,
            lastActivityAt: lastActivity);

        context.SetState(presence);

        _logger.SituationResolved(
            presence.Id,
            presence.TimeZoneId,
            presence.Telemetry?.Channel);

        // 4. Render and weave segment with prompt coordinates
        var content = _situationRenderer.Render(presence);
        if (!string.IsNullOrWhiteSpace(content))
        {
            _logger.SituationRendered(presence.Id, content.Length);
            var coordinates = presence.Coordinates with
            {
                Role = VKChatRole.System,
                TagName = presence.Coordinates.TagName ?? SituationConstants.XmlTags.SituationalPresence,
                RelativeDepth = presence.Coordinates.RelativeDepth ?? VKPromptRelativeDepth.AfterPersona
            };
            context.AddSegment(coordinates.ToSegment(content, presence.TokenCount));
        }

        SituationDiagnostics.RecordSituationsResolved(1, "Situation");

        return VKResult.Success(); // [CS.01]
    }
}
