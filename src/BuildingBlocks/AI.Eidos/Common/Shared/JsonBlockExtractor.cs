using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Reusable utility for extracting and locally repairing clean JSON candidate payloads from raw LLM output,
/// stripping reasoning chains (such as &lt;think&gt; tags) and isolating markdown code blocks.
/// Thread-safe, O(n), and hardened against catastrophic regex backtracking and valid-JSON corruption.
/// </summary>
internal static class JsonBlockExtractor
{
    private static readonly Regex ThinkTagRegex = new(
        @"<think>[\s\S]*?</think>",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    /// <summary>
    /// Strips thinking/reasoning blocks (e.g., &lt;think&gt;...&lt;/think&gt;) from raw LLM text.
    /// </summary>
    public static string StripThinkingBlocks(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        return ThinkTagRegex.Replace(rawText, string.Empty).Trim();
    }

    /// <summary>
    /// Extracts the most viable JSON payload from raw text without mutating JSON syntax,
    /// short-circuiting immediately if the trimmed input is already valid JSON.
    /// </summary>
    public static string ExtractJsonBlock(string rawText)
    {
        return ExtractInternal(rawText, extractMarkdown: true, repairSyntax: false);
    }

    /// <summary>
    /// Performs deterministic, O(n) local syntax repair on JSON payloads without invoking an LLM:
    /// short-circuits on valid JSON, strips UTF-8 BOM, optionally isolates markdown fences / outer JSON,
    /// and removes trailing (or consecutive trailing) commas before '}' or ']' outside string literals.
    /// </summary>
    public static string RepairLocalJsonSyntax(string rawJson, bool extractMarkdown = true)
    {
        return ExtractInternal(rawJson, extractMarkdown, repairSyntax: true);
    }

    /// <summary>
    /// Validates if the string parses as a valid JSON object or array.
    /// </summary>
    public static bool IsValidJson(string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(candidate);
            return doc.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string ExtractInternal(string rawText, bool extractMarkdown, bool repairSyntax)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        var trimmed = rawText.TrimStart('\uFEFF').Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return string.Empty;
        }

        // Valid-JSON short-circuit: never corrupt valid JSON containing <think> or markdown fences inside strings.
        if (IsValidJson(trimmed))
        {
            return trimmed;
        }

        var sanitized = StripThinkingBlocks(trimmed);
        if (string.IsNullOrWhiteSpace(sanitized))
        {
            return string.Empty;
        }

        if (IsValidJson(sanitized))
        {
            return sanitized;
        }

        if (extractMarkdown)
        {
            var fenceCandidates = ExtractMarkdownFenceCandidates(sanitized);
            for (int i = fenceCandidates.Count - 1; i >= 0; i--)
            {
                var candidate = repairSyntax ? StripTrailingCommas(fenceCandidates[i]) : fenceCandidates[i];
                if (IsValidJson(candidate))
                {
                    return candidate;
                }
            }
        }

        var balancedCandidates = FindBalancedJsonCandidates(sanitized);
        for (int i = balancedCandidates.Count - 1; i >= 0; i--)
        {
            var candidate = repairSyntax ? StripTrailingCommas(balancedCandidates[i]) : balancedCandidates[i];
            if (IsValidJson(candidate))
            {
                return candidate;
            }
        }

        return repairSyntax ? StripTrailingCommas(sanitized) : sanitized;
    }

    private static List<string> ExtractMarkdownFenceCandidates(string text)
    {
        var results = new List<string>();
        int index = 0;

        while (index < text.Length)
        {
            var openIdx = text.IndexOf("```", index, StringComparison.Ordinal);
            if (openIdx < 0)
            {
                break;
            }

            var afterFence = openIdx + 3;
            // Skip optional language tag (e.g. "json") up to newline or first JSON opener on same line.
            int contentStart = afterFence;
            while (contentStart < text.Length &&
                   text[contentStart] != '\n' &&
                   text[contentStart] != '{' &&
                   text[contentStart] != '[' &&
                   !StartsWithFence(text, contentStart))
            {
                contentStart++;
            }

            if (contentStart < text.Length && text[contentStart] == '\n')
            {
                contentStart++;
            }

            var closeIdx = text.IndexOf("```", contentStart, StringComparison.Ordinal);
            if (closeIdx < 0)
            {
                break;
            }

            var inner = text[contentStart..closeIdx].Trim();
            if (!string.IsNullOrWhiteSpace(inner))
            {
                results.Add(inner);
            }

            index = closeIdx + 3;
        }

        return results;
    }

    private static bool StartsWithFence(string text, int index)
        => index + 2 < text.Length && text[index] == '`' && text[index + 1] == '`' && text[index + 2] == '`';

    private static List<string> FindBalancedJsonCandidates(string text)
    {
        var candidates = new List<string>();
        int i = 0;

        while (i < text.Length)
        {
            char opener = text[i];
            if (opener is not '{' and not '[')
            {
                i++;
                continue;
            }

            if (TryReadBalancedSpan(text, i, out int endIndex))
            {
                candidates.Add(text[i..(endIndex + 1)].Trim());
                i = endIndex + 1;
            }
            else
            {
                i++;
            }
        }

        return candidates;
    }

    private static bool TryReadBalancedSpan(string text, int startIndex, out int endIndex)
    {
        var stack = new Stack<char>();
        stack.Push(text[startIndex] == '{' ? '}' : ']');

        bool inString = false;
        bool escaped = false;

        for (int i = startIndex + 1; i < text.Length; i++)
        {
            char c = text[i];

            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }
                continue;
            }

            if (c == '"')
            {
                inString = true;
            }
            else if (c == '{')
            {
                stack.Push('}');
            }
            else if (c == '[')
            {
                stack.Push(']');
            }
            else if (c == '}' || c == ']')
            {
                if (stack.Count == 0 || stack.Peek() != c)
                {
                    endIndex = -1;
                    return false;
                }

                stack.Pop();
                if (stack.Count == 0)
                {
                    endIndex = i;
                    return true;
                }
            }
        }

        endIndex = -1;
        return false;
    }

    private static string StripTrailingCommas(string input)
    {
        var sb = new StringBuilder(input.Length);
        var inString = false;
        var escaped = false;

        for (int i = 0; i < input.Length; i++)
        {
            var c = input[i];

            if (inString)
            {
                sb.Append(c);
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }
                continue;
            }

            if (c == '"')
            {
                inString = true;
                sb.Append(c);
                continue;
            }

            if (c == ',')
            {
                int lookahead = i + 1;
                while (lookahead < input.Length && (char.IsWhiteSpace(input[lookahead]) || input[lookahead] == ','))
                {
                    lookahead++;
                }

                if (lookahead < input.Length && (input[lookahead] == '}' || input[lookahead] == ']'))
                {
                    // Skip the entire run of trailing/consecutive commas; preserve any whitespace before '}' or ']'.
                    i = lookahead - 1;
                    continue;
                }
            }

            sb.Append(c);
        }

        return sb.ToString();
    }
}
