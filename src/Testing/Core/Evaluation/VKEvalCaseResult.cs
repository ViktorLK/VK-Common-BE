namespace VK.Blocks.Testing;

/// <summary>
/// Represents the outcome of evaluating a single test case within an evaluation suite.
/// </summary>
public sealed record VKEvalCaseResult
{
    /// <summary>
    /// Gets the unique identifier of the evaluated case.
    /// </summary>
    public required string CaseId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the case satisfied its expectations.
    /// </summary>
    public required bool Passed { get; init; }

    /// <summary>
    /// Gets the end-to-end execution duration in milliseconds.
    /// </summary>
    public required double LatencyMs { get; init; }

    /// <summary>
    /// Gets the failure reason when <see cref="Passed"/> is <see langword="false"/>.
    /// </summary>
    public string? FailureReason { get; init; }

    /// <summary>
    /// Gets optional per-gate or per-dimension pass flags for granular accuracy reporting.
    /// </summary>
    public IReadOnlyDictionary<string, bool>? Dimensions { get; init; }

    /// <summary>
    /// Gets optional diagnostic metadata (such as confidence scores or model IDs).
    /// </summary>
    public string? Details { get; init; }
}
