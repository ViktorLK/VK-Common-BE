using System;
using System.Collections.Generic;
using System.Linq;

namespace VK.Blocks.AI.Psyche.Weaving.Internal;

/// <summary>
/// Ephemeral per-turn state recording which prompt segments received volatile template variable substitutions
/// during <see cref="DefaultPromptReplacementTask"/> so <see cref="DefaultPromptCacheAdvisorTask"/> can inspect
/// prefix cacheability after substitution has already replaced placeholder tokens.
/// </summary>
internal sealed class PromptReplacementVolatilityState
{
    private readonly Dictionary<VKPromptSegment, IReadOnlyList<string>> _segmentHits =
        new(ReferenceEqualityComparer.Instance);

    public void RecordHits(VKPromptSegment segment, IReadOnlyList<string> variableNames)
    {
        if (variableNames.Count > 0)
        {
            _segmentHits[segment] = variableNames;
        }
    }

    public bool TryGetHits(VKPromptSegment segment, out IReadOnlyList<string> variableNames)
        => _segmentHits.TryGetValue(segment, out variableNames!);

    /// <summary>
    /// Scans <paramref name="content"/> for <c>{{VariableName}}</c> placeholders matching <paramref name="volatileLookup"/>
    /// without allocating regular expressions (CS.04).
    /// </summary>
    public static List<string>? FindVolatilePlaceholders(string content, HashSet<string> volatileLookup)
    {
        if (string.IsNullOrEmpty(content) || volatileLookup.Count == 0)
        {
            return null;
        }

        List<string>? matches = null;
        var span = content.AsSpan();
        int searchIndex = 0;

        while (searchIndex < span.Length)
        {
            int openIndex = span[searchIndex..].IndexOf("{{", StringComparison.Ordinal);
            if (openIndex < 0)
            {
                break;
            }

            int tokenStart = searchIndex + openIndex + 2;
            int closeOffset = span[tokenStart..].IndexOf("}}", StringComparison.Ordinal);
            if (closeOffset < 0)
            {
                break;
            }

            var inner = span.Slice(tokenStart, closeOffset).Trim();
            if (!inner.IsEmpty)
            {
                string key = inner.ToString();
                if (volatileLookup.Contains(key))
                {
                    matches ??= [];
                    if (!matches.Contains(key, StringComparer.OrdinalIgnoreCase))
                    {
                        matches.Add(key);
                    }
                }
            }

            searchIndex = tokenStart + closeOffset + 2;
        }

        return matches;
    }

    public static HashSet<string> BuildVolatileLookup(IReadOnlyList<string>? configuredNames)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (configuredNames is null)
        {
            return set;
        }

        foreach (var name in configuredNames)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                set.Add(name.Trim());
            }
        }

        return set;
    }
}
