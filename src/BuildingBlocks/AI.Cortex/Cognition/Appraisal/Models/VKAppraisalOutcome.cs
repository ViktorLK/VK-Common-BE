namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Represents a forecasted outcome or conversational branch identified during pragmatic appraisal.
/// Follows AP.01.
/// </summary>
public sealed record VKAppraisalOutcome
{
    /// <summary>
    /// Gets the narrative description of what is projected to occur.
    /// </summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// Gets the estimated likelihood or confidence of this outcome (0.0 to 1.0).
    /// </summary>
    public double Likelihood { get; init; }
}
