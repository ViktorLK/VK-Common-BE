using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Psyche.Weaving.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche.Weaving.Internal;

/// <summary>
/// Non-intrusive Prompt Cache Advisor (PCA) that inspects prompt segment volatility and variable placements
/// during the weaving stage without imposing hard restrictions or failing execution (AP.07).
/// Emits structured warnings via <see cref="ILogger"/>, OpenTelemetry Activity tags (<c>ai.psyche.cache.warning</c>),
/// metrics, and <see cref="VKPsycheResponse.Metadata"/> when volatile variables or per-turn RAG dynamic segments
/// are placed within or before static/warm prefixes.
/// </summary>
internal sealed class DefaultPromptCacheAdvisorTask : IVKWeavingPipelineTask
{
    private readonly IVKTokenCounter _tokenCounter;
    private readonly VKWeavingOptions _options;
    private readonly ILogger<DefaultPromptCacheAdvisorTask> _logger;

    public DefaultPromptCacheAdvisorTask(
        IVKTokenCounter tokenCounter,
        VKWeavingOptions options,
        ILogger<DefaultPromptCacheAdvisorTask> logger)
    {
        _tokenCounter = VKGuard.NotNull(tokenCounter);
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
    }

    public VKPipelineSchedule Schedule => new(VKWeavingTaskOrder.CacheAdvisor);

    public Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var weavingArgs = context.Args<VKWeavingArgs>();
        bool enabled = weavingArgs?.EnableCacheAdvisor ?? _options.EnableCacheAdvisor;
        if (!enabled || context.Segments.Count == 0)
        {
            return Task.FromResult(VKResult.Success());
        }

        // Only relative (prefix) segments affect implicit LLM prefix caching; timeline segments are interleaved after the prefix.
        var relativeSegments = context.Segments
            .Where(static s => s.Coordinates.TimelineDepth is null && !string.IsNullOrWhiteSpace(s.Payload.Content))
            .OrderBy(static s => s.Coordinates.LayoutOrder)
            .ThenBy(static s => s.Coordinates.DepthPriority)
            .ToList();

        if (relativeSegments.Count == 0)
        {
            return Task.FromResult(VKResult.Success());
        }

        var volatilityState = context.State<PromptReplacementVolatilityState>();
        var volatileLookup = PromptReplacementVolatilityState.BuildVolatileLookup(
            weavingArgs?.VolatileVariableNames ?? _options.VolatileVariableNames);

        int count = relativeSegments.Count;
        var tokenCounts = new int[count];
        var isStaticTier = new bool[count];
        var volatileVarsPerSegment = new IReadOnlyList<string>?[count];

        for (int i = 0; i < count; i++)
        {
            var seg = relativeSegments[i];
            tokenCounts[i] = seg.Payload.TokenCount > 0
                ? seg.Payload.TokenCount
                : _tokenCounter.CountTokens(seg.Payload.Content);

            isStaticTier[i] = IsStaticOrWarmTier(seg.Coordinates.Tier);

            IReadOnlyList<string>? hits = null;
            if (volatilityState is not null && volatilityState.TryGetHits(seg, out var replacedHits))
            {
                hits = replacedHits;
            }

            // Also inspect unrendered {{VolatileVar}} placeholders in case replacement was skipped or partial.
            var unrenderedHits = PromptReplacementVolatilityState.FindVolatilePlaceholders(seg.Payload.Content, volatileLookup);
            if (unrenderedHits is { Count: > 0 })
            {
                if (hits is null)
                {
                    hits = unrenderedHits;
                }
                else
                {
                    var merged = new List<string>(hits);
                    foreach (var v in unrenderedHits)
                    {
                        if (!merged.Contains(v, StringComparer.OrdinalIgnoreCase))
                        {
                            merged.Add(v);
                        }
                    }

                    hits = merged;
                }
            }

            volatileVarsPerSegment[i] = hits;
        }

        // Suffix sum of static/warm prefix tokens strictly following index i.
        var staticTokensAfter = new int[count];
        int runningStaticTokens = 0;
        for (int i = count - 1; i >= 0; i--)
        {
            staticTokensAfter[i] = runningStaticTokens;
            if (isStaticTier[i])
            {
                runningStaticTokens += tokenCounts[i];
            }
        }

        List<VKPromptCacheWarning>? warnings = null;

        for (int i = 0; i < count; i++)
        {
            var seg = relativeSegments[i];
            var volatileVars = volatileVarsPerSegment[i];
            int trailingStatic = staticTokensAfter[i];

            if (volatileVars is { Count: > 0 })
            {
                // A volatile variable inside a static/warm segment invalidates that segment's remaining prefix plus all following static segments.
                // A volatile variable inside a dynamic segment invalidates any following static/warm prefix segments.
                int affectedTokens = isStaticTier[i] ? tokenCounts[i] + trailingStatic : trailingStatic;
                if (affectedTokens > 0)
                {
                    warnings ??= [];
                    foreach (var variableName in volatileVars)
                    {
                        string tagLabel = string.IsNullOrWhiteSpace(seg.Coordinates.TagName)
                            ? seg.Coordinates.Tier.ToString()
                            : seg.Coordinates.TagName;

                        warnings.Add(new VKPromptCacheWarning
                        {
                            Code = VKPromptCacheWarningCodes.VolatileVariableBeforeStaticPrefix,
                            Message = $"Volatile variable '{{{{{variableName}}}}}' in prefix segment '{tagLabel}' (LayoutOrder={seg.Coordinates.LayoutOrder}) invalidates ~{affectedTokens} static/warm prefix tokens. Move volatile data to a timeline or trailing segment to preserve LLM prefix caching.",
                            SegmentTagName = seg.Coordinates.TagName,
                            LayoutOrder = seg.Coordinates.LayoutOrder,
                            VariableName = variableName,
                            AffectedStaticTokenCount = affectedTokens
                        });
                    }
                }
            }
            else if (!isStaticTier[i] && trailingStatic > 0)
            {
                // Per-turn dynamic or RAG Knowledge segment placed before static/warm prefixes.
                warnings ??= [];
                string tagLabel = string.IsNullOrWhiteSpace(seg.Coordinates.TagName)
                    ? seg.Coordinates.Tier.ToString()
                    : seg.Coordinates.TagName;

                warnings.Add(new VKPromptCacheWarning
                {
                    Code = VKPromptCacheWarningCodes.DynamicSegmentBeforeStaticPrefix,
                    Message = $"Dynamic/RAG segment '{tagLabel}' (Tier={seg.Coordinates.Tier}, LayoutOrder={seg.Coordinates.LayoutOrder}) is placed before ~{trailingStatic} static/warm prefix tokens. Place per-turn dynamic chunks after Persona/Directive prefixes or in a timeline slot to preserve LLM prefix caching.",
                    SegmentTagName = seg.Coordinates.TagName,
                    LayoutOrder = seg.Coordinates.LayoutOrder,
                    AffectedStaticTokenCount = trailingStatic
                });
            }
        }

        if (warnings is { Count: > 0 })
        {
            EmitAdvisories(context, warnings);
        }

        return Task.FromResult(VKResult.Success());
    }

    private static bool IsStaticOrWarmTier(VKPromptTierType tier)
        => tier is VKPromptTierType.Directive
            or VKPromptTierType.Persona
            or VKPromptTierType.Pattern
            or VKPromptTierType.Profile;

    private void EmitAdvisories(VKPsycheContext context, List<VKPromptCacheWarning> warnings)
    {
        foreach (var warning in warnings)
        {
            _logger.CachePrefixWarning(
                context.Request.SessionId,
                warning.Code,
                warning.Message,
                warning.AffectedStaticTokenCount);

            WeavingDiagnostics.RecordCacheWarning(1, warning.Code);
        }

        var currentActivity = Activity.Current;
        if (currentActivity is not null)
        {
            var summary = string.Join("; ", warnings.Select(static w => w.Code).Distinct(StringComparer.Ordinal));
            currentActivity.SetTag(VKWeavingDiagnosticsConstants.Tags.CacheWarning, summary);
            currentActivity.SetTag(VKWeavingDiagnosticsConstants.Tags.CacheWarningCount, warnings.Count);
        }

        context.ResponseBuilder.Metadata[VKWeavingDiagnosticsConstants.MetadataKeys.CacheWarnings] = warnings.AsReadOnly();
    }
}
