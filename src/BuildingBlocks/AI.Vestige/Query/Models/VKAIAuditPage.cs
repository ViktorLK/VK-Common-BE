using System.Collections.Generic;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// A single keyset-paginated page of audit metadata records.
/// </summary>
public sealed record VKAIAuditPage
{
    public required IReadOnlyList<VKAIAuditRecord> Items { get; init; }
    public string? NextCursor { get; init; }
    public bool HasMore { get; init; }
}
