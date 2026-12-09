using System;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Synapse.Cost.Internal;

// [AP.01] sealed
internal sealed class DefaultAICostCalculator : IVKAICostCalculator
{
    private readonly IVKAIPriceSource _priceSource;
    private readonly VKCostOptions _options;
    private readonly TimeProvider _timeProvider;

    public DefaultAICostCalculator(
        IVKAIPriceSource priceSource,
        VKCostOptions options,
        TimeProvider timeProvider)
    {
        _priceSource = VKGuard.NotNull(priceSource);
        _options = VKGuard.NotNull(options);
        _timeProvider = VKGuard.NotNull(timeProvider);
    }

    public VKAICostResult CalculateCost(
        string provider,
        string modelId,
        long inputTokens,
        long outputTokens,
        long cachedTokens = 0,
        long reasoningTokens = 0)
    {
        if (!_options.Enabled)
        {
            return VKAICostResult.Unpriced;
        }

        var pricing = _priceSource.GetPricing(provider, modelId, _timeProvider.GetUtcNow());
        if (pricing is null)
        {
            return VKAICostResult.Unpriced;
        }

        long safeInput = Math.Max(0L, inputTokens);
        long safeOutput = Math.Max(0L, outputTokens);
        long safeCached = Math.Max(0L, cachedTokens);
        long safeReasoning = Math.Max(0L, reasoningTokens);

        decimal inputCost;
        decimal cachedCost;
        if (pricing.CostPer1KCachedTokens > 0m)
        {
            long nonCachedInput = Math.Max(0L, safeInput - safeCached);
            inputCost = (nonCachedInput / 1000m) * pricing.CostPer1KInputTokens;
            cachedCost = (safeCached / 1000m) * pricing.CostPer1KCachedTokens;
        }
        else
        {
            inputCost = (safeInput / 1000m) * pricing.CostPer1KInputTokens;
            cachedCost = 0m;
        }

        decimal outputCost;
        decimal reasoningCost;
        if (pricing.CostPer1KReasoningTokens > 0m)
        {
            long nonReasoningOutput = Math.Max(0L, safeOutput - safeReasoning);
            outputCost = (nonReasoningOutput / 1000m) * pricing.CostPer1KOutputTokens;
            reasoningCost = (safeReasoning / 1000m) * pricing.CostPer1KReasoningTokens;
        }
        else
        {
            outputCost = (safeOutput / 1000m) * pricing.CostPer1KOutputTokens;
            reasoningCost = 0m;
        }

        return VKAICostResult.Priced(inputCost + outputCost + cachedCost + reasoningCost);
    }
}
