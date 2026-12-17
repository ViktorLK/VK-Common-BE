namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Represents a forecasted conversational risk or pitfall identified during pragmatic appraisal.
/// Follows AP.01.
/// </summary>
public sealed record VKAppraisalRisk
{
    /// <summary>
    /// Gets the description of the identified risk.
    /// </summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// Gets the anticipated severity ("Low", "Medium", "High", "Critical").
    /// </summary>
    public string Severity { get; init; } = "Medium";

    /// <summary>
    /// Gets an actionable hint or preemptive guidance to mitigate the risk.
    /// </summary>
    public string? MitigationHint { get; init; }
}
