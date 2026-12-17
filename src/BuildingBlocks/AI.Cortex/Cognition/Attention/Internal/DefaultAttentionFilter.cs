using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.Cognition.Attention.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Attention.Internal;

/// <summary>
/// Default implementation of <see cref="IVKAttentionFilter"/> performing deterministic semantic salience
/// arbitration while strictly preserving mandatory constitutional and safety directives ([CTX-10]).
/// </summary>
internal sealed class DefaultAttentionFilter : IVKAttentionFilter
{
    private const double MaxLexicalBoost = 0.25;

    private readonly VKAttentionOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DefaultAttentionFilter> _logger;

    public DefaultAttentionFilter(
        VKAttentionOptions options,
        TimeProvider timeProvider,
        ILogger<DefaultAttentionFilter> logger)
    {
        _options = VKGuard.NotNull(options);
        _timeProvider = VKGuard.NotNull(timeProvider);
        _logger = VKGuard.NotNull(logger);
    }

    /// <inheritdoc />
    public Task<VKResult<VKAttentionFocus>> FocusAsync(
        string input,
        IEnumerable<VKAttentionItem> candidates,
        VKAttentionArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(input);
        VKGuard.NotNull(candidates);
        cancellationToken.ThrowIfCancellationRequested();

        var startTimestamp = _timeProvider.GetTimestamp();
        var effectiveOptions = args.Merge(_options);

        try
        {
            var mandatoryById = new Dictionary<string, VKAttentionItem>(StringComparer.Ordinal);
            var electiveById = new Dictionary<string, VKAttentionItem>(StringComparer.Ordinal);

            foreach (var item in candidates)
            {
                if (item is null || string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Content))
                {
                    continue;
                }

                if (IsProtectedMandatory(item))
                {
                    if (!mandatoryById.TryGetValue(item.Id, out var existing) || item.SaliencyScore > existing.SaliencyScore)
                    {
                        mandatoryById[item.Id] = item with { IsMandatory = true };
                    }
                    electiveById.Remove(item.Id);
                }
                else if (!mandatoryById.ContainsKey(item.Id))
                {
                    if (!electiveById.TryGetValue(item.Id, out var existing) || item.SaliencyScore > existing.SaliencyScore)
                    {
                        electiveById[item.Id] = item;
                    }
                }
            }

            // Mandatory instructions are NEVER subject to SaliencyThreshold or MaxFocusItems truncation (CTX-10).
            var mandatoryItems = mandatoryById.Values
                .OrderByDescending(i => i.SaliencyScore)
                .ToList();

            var inputTokens = effectiveOptions.EnableLexicalBoost && !string.IsNullOrWhiteSpace(input)
                ? Tokenize(input)
                : null;

            var scoredElective = new List<(VKAttentionItem Item, double EffectiveScore)>(electiveById.Count);
            foreach (var item in electiveById.Values)
            {
                var baseScore = Math.Clamp(item.SaliencyScore, 0.0, 1.0);
                var boost = inputTokens is { Count: > 0 }
                    ? ComputeLexicalBoost(inputTokens, item.Content)
                    : 0.0;
                var effectiveScore = Math.Clamp(baseScore + boost, 0.0, 1.0);

                scoredElective.Add((item with { SaliencyScore = effectiveScore }, effectiveScore));
            }

            var maxFocusItems = Math.Max(1, effectiveOptions.MaxFocusItems);
            var threshold = Math.Clamp(effectiveOptions.SaliencyThreshold, 0.0, 1.0);

            var focusedItems = scoredElective
                .Where(x => x.EffectiveScore >= threshold)
                .OrderByDescending(x => x.EffectiveScore)
                .Take(maxFocusItems)
                .Select(x => x.Item)
                .ToList();

            if (focusedItems.Count == 0 && effectiveOptions.RetainTopFallbackItem && scoredElective.Count > 0)
            {
                focusedItems.Add(scoredElective.OrderByDescending(x => x.EffectiveScore).First().Item);
            }

            var totalCount = mandatoryItems.Count + scoredElective.Count;
            var admittedCount = mandatoryItems.Count + focusedItems.Count;
            var suppressedCount = Math.Max(0, scoredElective.Count - focusedItems.Count);
            var primaryConstraint = mandatoryItems.FirstOrDefault()?.Content;

            var topSource = mandatoryItems.FirstOrDefault()?.Source
                ?? focusedItems.FirstOrDefault()?.Source
                ?? "None";

            var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            AttentionDiagnostics.RecordCandidatesEvaluated(totalCount, topSource);
            AttentionDiagnostics.RecordItemsAdmitted(admittedCount, topSource);
            AttentionDiagnostics.RecordFilterDuration(elapsedMs, admittedCount);
            _logger.AttentionFocusedSuccess(totalCount, mandatoryItems.Count, focusedItems.Count, suppressedCount);

            var focus = new VKAttentionFocus
            {
                MandatoryItems = mandatoryItems,
                FocusedItems = focusedItems,
                PrimaryConstraint = primaryConstraint,
                KeyEntities = [],
                TotalCandidateCount = totalCount,
                SuppressedCount = suppressedCount
            };

            return Task.FromResult(VKResult.Success(focus));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.AttentionFilteringFailed(ex.GetType().Name);
            return Task.FromResult(VKResult.Failure<VKAttentionFocus>(VKAttentionErrors.FilteringFailed));
        }
    }

    private static bool IsProtectedMandatory(VKAttentionItem item)
    {
        if (item.IsMandatory)
        {
            return true;
        }

        return string.Equals(item.Source, "Directive", StringComparison.OrdinalIgnoreCase)
            || string.Equals(item.Source, "Safety", StringComparison.OrdinalIgnoreCase)
            || string.Equals(item.Source, "Constitution", StringComparison.OrdinalIgnoreCase);
    }

    private static HashSet<string> Tokenize(string text)
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var start = -1;

        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsLetterOrDigit(text[i]))
            {
                if (start < 0)
                {
                    start = i;
                }
            }
            else if (start >= 0)
            {
                if (i - start >= 2)
                {
                    tokens.Add(text[start..i]);
                }
                start = -1;
            }
        }

        if (start >= 0 && text.Length - start >= 2)
        {
            tokens.Add(text[start..]);
        }

        return tokens;
    }

    private static double ComputeLexicalBoost(HashSet<string> inputTokens, string content)
    {
        var contentTokens = Tokenize(content);
        if (contentTokens.Count == 0)
        {
            return 0.0;
        }

        var overlap = 0;
        foreach (var token in inputTokens)
        {
            if (contentTokens.Contains(token))
            {
                overlap++;
            }
        }

        if (overlap == 0)
        {
            return 0.0;
        }

        var ratio = (double)overlap / Math.Min(inputTokens.Count, 6);
        return Math.Min(MaxLexicalBoost, ratio * MaxLexicalBoost);
    }
}
