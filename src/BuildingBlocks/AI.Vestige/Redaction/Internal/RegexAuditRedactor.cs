using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Redaction.Internal;

/// <summary>
/// Built-in regex and JSON field-blacklist one-way redactor with strict per-match timeout enforcement.
/// </summary>
internal sealed class RegexAuditRedactor : IVKAIAuditRedactor
{
    private static readonly string[] s_defaultPatterns =
    [
        // Email addresses
        @"[a-zA-Z0-9._%+\-]+@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,}",
        // Bearer / JWT tokens
        @"(?i)\bBearer\s+[A-Za-z0-9\-._~+/]+=*",
        // Common API key prefixes (sk-, pk-, ghp_, AKIA)
        @"\b(?:sk-[A-Za-z0-9]{16,}|ghp_[A-Za-z0-9]{20,}|AKIA[0-9A-Z]{16})\b"
    ];

    private readonly record struct RedactionRule(Regex Regex, bool PreserveOuterGroups);

    private readonly RedactionRule[] _rules;
    private readonly string _replacement;

    public RegexAuditRedactor(VKAIRedactionOptions options)
    {
        VKGuard.NotNull(options);
        _replacement = string.IsNullOrEmpty(options.Replacement) ? "[REDACTED]" : options.Replacement;
        var timeout = TimeSpan.FromMilliseconds(Math.Max(1, options.RegexTimeoutMs));

        var ruleList = new List<RedactionRule>();

        if (options.UseDefaultPatterns)
        {
            foreach (var pattern in s_defaultPatterns)
            {
                ruleList.Add(new RedactionRule(
                    new Regex(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant, timeout),
                    PreserveOuterGroups: false));
            }
        }

        foreach (var pattern in options.Patterns)
        {
            if (!string.IsNullOrWhiteSpace(pattern))
            {
                ruleList.Add(new RedactionRule(
                    new Regex(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant, timeout),
                    PreserveOuterGroups: false));
            }
        }

        foreach (var field in options.FieldBlacklist)
        {
            if (!string.IsNullOrWhiteSpace(field))
            {
                var escaped = Regex.Escape(field);
                // Matches JSON-style "field": "value"
                var fieldPattern = $@"(?i)(""{escaped}""\s*:\s*"")([^""\\]*(?:\\.[^""\\]*)*)("")";
                ruleList.Add(new RedactionRule(
                    new Regex(fieldPattern, RegexOptions.Compiled | RegexOptions.CultureInvariant, timeout),
                    PreserveOuterGroups: true));
            }
        }

        _rules = [.. ruleList];
    }

    public VKResult<VKAIAuditPayload> Redact(VKAIAuditPayload payload)
    {
        VKGuard.NotNull(payload);

        try
        {
            var redacted = payload with
            {
                RequestPayload = RedactString(payload.RequestPayload),
                ResponsePayload = RedactString(payload.ResponsePayload),
                ToolPayload = RedactString(payload.ToolPayload),
                GuardrailDetail = RedactString(payload.GuardrailDetail)
            };

            return VKResult.Success(redacted);
        }
        catch (RegexMatchTimeoutException)
        {
            return VKResult.Failure<VKAIAuditPayload>(VKAIVestigeErrors.RedactionTimeout);
        }
        catch (Exception)
        {
            return VKResult.Failure<VKAIAuditPayload>(VKAIVestigeErrors.RedactionFailed);
        }
    }

    private string? RedactString(string? input)
    {
        if (string.IsNullOrEmpty(input) || _rules.Length == 0)
        {
            return input;
        }

        string current = input;
        foreach (var rule in _rules)
        {
            current = rule.PreserveOuterGroups
                ? rule.Regex.Replace(current, $"$1{_replacement}$3")
                : rule.Regex.Replace(current, _replacement);
        }

        return current;
    }
}
