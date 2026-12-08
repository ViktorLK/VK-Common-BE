using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.Cortex.TurnOrchestration.Internal;

/// <summary>
/// Startup validator ensuring Turn Orchestration options are valid and real resilience wiring is present
/// unless explicitly waived via <c>AllowNoOpResilience</c>.
/// Follows [AP.01], [AP.06], [BB.05], and [CS.07].
/// </summary>
internal sealed class TurnOrchestrationStartupValidator(IServiceProvider serviceProvider) : IValidateOptions<VKTurnOrchestrationOptions>
{
    private readonly IServiceProvider _serviceProvider = VKGuard.NotNull(serviceProvider); // [AP.01]

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, VKTurnOrchestrationOptions options)
    {
        if (options is null)
        {
            return ValidateOptionsResult.Fail("VKTurnOrchestrationOptions cannot be null.");
        }

        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();

        if (options.Timeout is { } timeout && timeout <= TimeSpan.Zero)
        {
            failures.Add("VKTurnOrchestrationOptions.Timeout must be greater than TimeSpan.Zero when specified.");
        }

        // [CS.07] Optional probe for parent AI options to honor shared AllowNoOpResilience setting.
        var aiOptions = _serviceProvider.GetService<VKAIOptions>();

        bool allowNoOp = options.AllowNoOpResilience || (aiOptions?.AllowNoOpResilience == true);
        if (!allowNoOp)
        {
            // [CS.07] Optional startup validation probes to reject missing or NoOp resilience wiring per [AP.06].
            var executor = _serviceProvider.GetService<IVKResilienceExecutor>();
            if (executor is null || executor.IsNoOp)
            {
                failures.Add("AI.Cortex prohibits NoOpResilienceExecutor and requires a real IVKResilienceExecutor (register VKResilienceBlock) unless AllowNoOpResilience is explicitly set to true.");
            }

            var registry = _serviceProvider.GetService<IVKPolicyRegistry>();
            if (registry is null)
            {
                failures.Add("AI.Cortex requires an IVKPolicyRegistry (register VKResilienceBlock) unless AllowNoOpResilience is explicitly set to true.");
            }
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(string.Join(" ", failures))
            : ValidateOptionsResult.Success;
    }
}
