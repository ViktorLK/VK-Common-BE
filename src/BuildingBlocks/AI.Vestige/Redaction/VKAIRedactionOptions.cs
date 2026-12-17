using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Options controlling pre-enqueue one-way payload redaction, field blacklisting, and regex timeout bounds.
/// </summary>
[VKOptions]
public sealed partial record VKAIRedactionOptions : IVKToggleableBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int RegexTimeoutMs { get; init; } = 100;
    public string Replacement { get; init; } = "[REDACTED]";
    public bool UseDefaultPatterns { get; init; } = true;
    public IReadOnlyList<string> Patterns { get; init; } = [];
    public IReadOnlyList<string> FieldBlacklist { get; init; } =
    [
        "password",
        "secret",
        "token",
        "authorization",
        "apiKey",
        "api_key",
        "accessToken",
        "access_token",
        "refreshToken",
        "refresh_token"
    ];
}
