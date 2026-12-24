using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Psyche.Echo.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche.Echo.Internal;

/// <summary>
/// Default implementation of the dialogue echo stage.
/// Retains and sliding-window trims short-term dialogue history using a 2-phase DDD retrieval model:
/// Phase 1: Queries lightweight metadata (VKEchoMetadata) to compute token/turn budgets in memory.
/// Phase 2: Fetches full dialogue content (VKEchoTrace) only for the retained message IDs.
/// Follows AP.01 (sealed class default) and CS.03.
/// </summary>
[VKTrace("psyche.stage.echo_extract")]
internal sealed class DefaultEchoExtractStage : IVKPsychePipelineStage
{
    /// <summary>
    /// Default token estimate used as a defensive fallback during Phase 1 metadata pruning
    /// when an echo trace does not carry a precalculated token count (e.g. legacy or mock data).
    /// </summary>
    private const int DefaultEstimatedTokenCount = 10;

    private readonly IVKEchoStore _echoStore;
    private readonly IVKPsycheSessionRepository _sessionRepository;
    private readonly IVKEchoRenderer _echoRenderer;
    private readonly IVKPsycheModelFactory _modelFactory;
    private readonly IVKTokenCounter _tokenCounter;
    private readonly VKEchoOptions _echoOptions;
    private readonly ILogger<DefaultEchoExtractStage> _logger;

    public DefaultEchoExtractStage(
        IVKEchoStore echoStore,
        IVKPsycheSessionRepository sessionRepository,
        IVKEchoRenderer echoRenderer,
        IVKPsycheModelFactory modelFactory,
        IVKTokenCounter tokenCounter,
        VKEchoOptions echoOptions,
        ILogger<DefaultEchoExtractStage> logger)
    {
        _echoStore = VKGuard.NotNull(echoStore); // [AP.01]
        _sessionRepository = VKGuard.NotNull(sessionRepository); // [AP.01]
        _echoRenderer = VKGuard.NotNull(echoRenderer); // [AP.01]
        _modelFactory = VKGuard.NotNull(modelFactory); // [AP.01]
        _tokenCounter = VKGuard.NotNull(tokenCounter); // [AP.01]
        _echoOptions = VKGuard.NotNull(echoOptions); // [AP.01]
        _logger = VKGuard.NotNull(logger); // [AP.01]
    }

    public VKPipelineSchedule Schedule => VKPsychePipelineScheduler.Before.PsycheEcho;
    public bool IsActive => _echoOptions.Enabled;
    public string TraceName => "psyche.stage.echo_extract";
    public string StageName => "EchoExtract";

    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context); // [AP.01]

        var echoOptions = context.Args<VKEchoArgs>().Merge(_echoOptions);
        if (!echoOptions.Enabled)
        {
            return VKResult.Success(); // [CS.01]
        }

        var session = context.State<VKSessionThread>();
        if (session is null)
        {
            return VKResult.Success(); // [CS.01]
        }

        // 0. Pre-build User Echo trace for current turn if UserInput exists
        var userInput = context.EffectiveUserInput;
        if (!string.IsNullOrWhiteSpace(userInput))
        {
            var userTokens = _tokenCounter.CountTokens(userInput);
            var userTrace = _modelFactory.CreateEcho(session.Id, VKChatRole.User, userInput, tokenCount: userTokens, createdAt: context.CreatedAt);
            context.UserEchoTrace = userTrace;
        }

        // 1. Phase 1: Fetch lightweight metadata (supports Continuous multi-level parent ancestry tracing and fork cutoffs)
        var allMetas = new List<VKEchoMetadata>();
        var currentSessionId = (VKSessionId?)session.Id;
        var mode = session.Mode;

        var visitedSessions = new HashSet<VKSessionId>();
        VKEchoId? cutoffEchoId = null;

        while (currentSessionId.HasValue && visitedSessions.Add(currentSessionId.Value))
        {
            var metadataResult = await _echoStore.GetMetadataAsync(currentSessionId.Value, cancellationToken).ConfigureAwait(false);
            if (metadataResult.IsSuccess && metadataResult.Value.Count > 0)
            {
                var metas = metadataResult.Value.ToList();

                // If a child session branched from this session at a specific fork point, cut off history after that checkpoint
                if (cutoffEchoId.HasValue)
                {
                    var cutoffIdx = metas.FindIndex(e => e.Id == cutoffEchoId.Value);
                    if (cutoffIdx >= 0)
                    {
                        metas = metas.Take(cutoffIdx + 1).ToList();
                    }
                }

                // Prepend parent echoes before child echoes
                allMetas.InsertRange(0, metas);
            }

            // Only trace parent dynamically if mode is Continuous
            if (mode == VKSessionMode.Continuous)
            {
                if (session.Id == currentSessionId.Value)
                {
                    cutoffEchoId = session.ForkPointEchoId;
                    currentSessionId = session.ParentSessionId;
                }
                else
                {
                    var sessionResult = await _sessionRepository.FindByIdAsync(currentSessionId.Value, cancellationToken).ConfigureAwait(false);
                    if (sessionResult.IsSuccess && sessionResult.Value is not null)
                    {
                        cutoffEchoId = sessionResult.Value.ForkPointEchoId;
                        currentSessionId = sessionResult.Value.ParentSessionId;
                    }
                    else
                    {
                        currentSessionId = null;
                        cutoffEchoId = null;
                    }
                }
            }
            else
            {
                break;
            }
        }

        if (allMetas.Count == 0)
        {
            return VKResult.Success();
        }

        // 2. Apply sliding window constraint (MaxWindowSize) if defined in request overrides or options
        var maxWindowSize = echoOptions.MaxWindowSize;
        if (maxWindowSize.HasValue && maxWindowSize.Value > 0 && allMetas.Count > maxWindowSize.Value)
        {
            allMetas = [.. allMetas.Skip(allMetas.Count - maxWindowSize.Value)];
        }

        // 3. Filter System Messages if disabled
        if (!echoOptions.IncludeSystemMessages)
        {
            allMetas.RemoveAll(e => e.Role == VKChatRole.System);
        }

        if (allMetas.Count == 0)
        {
            return VKResult.Success();
        }

        // 4. Resolve Effective Token Budget from Echo options and context TokenBudget
        int effectiveBudget = echoOptions.MaxTokens is > 0 ? echoOptions.MaxTokens.Value : int.MaxValue;
        if (context.TokenBudget?.TotalLimit is > 0 and var totalLimit)
        {
            int dynamicLimit = (int)(totalLimit * echoOptions.TokenBudgetRatio);
            effectiveBudget = Math.Min(effectiveBudget, dynamicLimit);
        }

        // 5. Trim dialogue metadata in-memory (from oldest to newest)
        var retainedMetas = new List<VKEchoMetadata>();

        if (echoOptions.PruneUnit == VKEchoPruneUnit.Turn)
        {
            // Prune by whole Turns (alternating user dialog steps)
            var turns = EchoTurnGrouper.Group(allMetas, m => m.Role);
            int currentTokensSum = 0;
            int retainedTurnsCount = 0;
            var maxTurns = echoOptions.MaxTurns;

            foreach (var turn in turns)
            {
                if (maxTurns.HasValue && retainedTurnsCount >= maxTurns.Value)
                {
                    break;
                }

                int turnTokens = turn.Sum(GetMetaTokens);
                if (currentTokensSum + turnTokens <= effectiveBudget)
                {
                    retainedMetas.InsertRange(0, turn); // Maintain oldest-first chronological order and intra-turn order
                    currentTokensSum += turnTokens;
                    retainedTurnsCount++;
                }
                else
                {
                    break; // Over budget: drop remaining oldest turns
                }
            }
        }
        else
        {
            // Prune message-by-message
            int currentTokensSum = 0;

            for (int i = allMetas.Count - 1; i >= 0; i--)
            {
                var item = allMetas[i];
                int itemTokens = GetMetaTokens(item);

                if (currentTokensSum + itemTokens <= effectiveBudget)
                {
                    retainedMetas.Insert(0, item); // Prepend to preserve oldest-first
                    currentTokensSum += itemTokens;
                }
                else
                {
                    break; // Over budget: drop remaining oldest messages
                }
            }
        }

        if (retainedMetas.Count == 0)
        {
            return VKResult.Success();
        }

        // 6. Phase 2: Fetch full dialogue traces for ONLY the retained message IDs
        var targetIds = retainedMetas.Select(m => m.Id).ToList();
        var tracesResult = await _echoStore.GetTracesByIdsAsync(targetIds, cancellationToken).ConfigureAwait(false);
        if (tracesResult.IsFailure)
        {
            return VKResult.Failure(tracesResult.Errors);
        }

        // Defensive ordering: align traces strictly with Phase 1 chronological order
        var traceMap = tracesResult.Value.ToDictionary(t => t.Id);
        var retained = retainedMetas
            .Where(m => traceMap.ContainsKey(m.Id))
            .Select(m => traceMap[m.Id])
            .ToList();

        for (var i = 0; i < retained.Count; i++)
        {
            var echo = retained[i];
            var renderedContent = _echoRenderer.Render(echo, context);
            context.AddEcho(new VKEchoFragment
            {
                Content = renderedContent,
                Role = echo.Role,
                TurnIndex = i,
                TokenCount = echo.TokenCount,
                CreatedAt = echo.CreatedAt
            });
        }

        var allMetasCount = allMetas.Count;
        var retainedCount = retained.Count;
        var trimmedCount = Math.Max(0, allMetasCount - retainedCount);
        _logger.EchoTrimmed(session.Id, allMetasCount, retainedCount);

        Activity.Current?.SetPsycheEchoCount(retainedCount, trimmedCount);
        if (retainedCount > 0)
        {
            EchoDiagnostics.RecordActiveEchoes(retainedCount, "EchoExtract");
        }
        if (trimmedCount > 0)
        {
            EchoDiagnostics.RecordTrimmedEchoes(trimmedCount, "EchoExtract");
        }

        return VKResult.Success();
    }


    private static int GetMetaTokens(VKEchoMetadata meta)
    {
        return meta.TokenCount > 0 ? meta.TokenCount : DefaultEstimatedTokenCount;
    }
}
