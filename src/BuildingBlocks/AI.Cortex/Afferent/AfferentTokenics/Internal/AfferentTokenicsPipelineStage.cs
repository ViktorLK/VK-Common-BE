using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.AfferentTokenics.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentTokenics.Internal;

internal sealed class AfferentTokenicsPipelineStage : IVKPsychePipelineStage
{
    private readonly IVKTokenCounter _tokenCounter;
    private readonly VKAfferentTokenicsOptions _options;
    private readonly ILogger<AfferentTokenicsPipelineStage> _logger;

    public bool IsActive => _options.Enabled;

    public VKPipelineSchedule Schedule => new(600, false, null, VKPipelinePhase.Before);

    public AfferentTokenicsPipelineStage(
        IVKTokenCounter tokenCounter,
        VKAfferentTokenicsOptions options,
        ILogger<AfferentTokenicsPipelineStage> logger)
    {
        _tokenCounter = VKGuard.NotNull(tokenCounter);
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
    }

    public Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var input = context.State<string>() ?? context.EffectiveUserInput;
        if (string.IsNullOrWhiteSpace(input))
        {
            return Task.FromResult(VKResult.Success());
        }

        if (input.Length > _options.MaxInputCharacters)
        {
            AfferentTokenicsDiagnostics.CharacterLimitExceeded(_logger, input.Length, _options.MaxInputCharacters);
            return Task.FromResult(VKResult.Failure(AfferentTokenicsErrors.CharacterLimitExceeded));
        }

        int tokenCount;
        try
        {
            tokenCount = _tokenCounter.CountTokens(input);
        }
        catch (Exception ex)
        {
            AfferentTokenicsDiagnostics.TokenCountingFailed(_logger, ex);
            return Task.FromResult(VKResult.Failure(AfferentTokenicsErrors.CountingFailed));
        }

        if (tokenCount > _options.MaxInputTokens && _options.EnforceHardLimit)
        {
            AfferentTokenicsDiagnostics.TokenBudgetExceeded(_logger, tokenCount, _options.MaxInputTokens);
            return Task.FromResult(VKResult.Failure(AfferentTokenicsErrors.BudgetExceeded));
        }

        float usageRatio = (float)tokenCount / _options.MaxInputTokens;
        if (usageRatio >= _options.BudgetWarningThreshold)
        {
            AfferentTokenicsDiagnostics.TokenBudgetWarning(_logger, tokenCount, _options.MaxInputTokens, usageRatio);
        }

        return Task.FromResult(VKResult.Success());
    }
}
