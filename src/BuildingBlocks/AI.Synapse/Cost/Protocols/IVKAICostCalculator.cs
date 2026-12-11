namespace VK.Blocks.AI.Synapse;

/// <summary>
/// Service contract for calculating token costs for AI models.
/// </summary>
public interface IVKAICostCalculator
{
    /// <summary>
    /// Calculates total USD cost based on inclusive token consumption.
    /// <paramref name="inputTokens"/> and <paramref name="outputTokens"/> represent total counts
    /// (including <paramref name="cachedTokens"/> and <paramref name="reasoningTokens"/>, respectively, matching MEAI <c>UsageDetails</c>);
    /// net deduction is applied when <c>CostPer1KCachedTokens &gt; 0</c> or <c>CostPer1KReasoningTokens &gt; 0</c>.
    /// </summary>
    VKAICostResult CalculateCost(
        string provider,
        string modelId,
        long inputTokens,
        long outputTokens,
        long cachedTokens = 0,
        long reasoningTokens = 0);
}
