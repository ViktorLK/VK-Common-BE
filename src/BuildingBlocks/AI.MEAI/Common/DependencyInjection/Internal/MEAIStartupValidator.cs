using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.MEAI.Common.DependencyInjection.Internal;

/// <summary>
/// Validates <see cref="VKAIMEAIOptions"/> resilience dependencies and time-budget invariants at startup.
/// </summary>
// [AP.01] [AP.04] [AP.06] [CS.07]
internal sealed class MEAIStartupValidator(IServiceProvider serviceProvider) : IValidateOptions<VKAIMEAIOptions>
{
    private readonly IServiceProvider _serviceProvider = VKGuard.NotNull(serviceProvider);

    public ValidateOptionsResult Validate(string? name, VKAIMEAIOptions options)
    {
        _ = name;
        VKGuard.NotNull(options);

        VKAIMEAITransportResilienceOptions? transport = options.TransportResilience;
        if (transport is null)
        {
            return ValidateOptionsResult.Fail("VKAIMEAIOptions.TransportResilience must not be null.");
        }

        List<string> failures = new();

        if (string.IsNullOrWhiteSpace(transport.PipelineName))
        {
            failures.Add("VKAIMEAIOptions.TransportResilience.PipelineName must not be empty.");
        }

        if (transport.MaxRetries < 0)
        {
            failures.Add("VKAIMEAIOptions.TransportResilience.MaxRetries must be greater than or equal to 0.");
        }

        if (transport.AttemptTimeout <= TimeSpan.Zero)
        {
            failures.Add("VKAIMEAIOptions.TransportResilience.AttemptTimeout must be greater than TimeSpan.Zero.");
        }

        if (transport.InitialRetryDelay < TimeSpan.Zero)
        {
            failures.Add("VKAIMEAIOptions.TransportResilience.InitialRetryDelay must be greater than or equal to TimeSpan.Zero.");
        }

        if (transport.MaxRetryDelay < TimeSpan.Zero)
        {
            failures.Add("VKAIMEAIOptions.TransportResilience.MaxRetryDelay must be greater than or equal to TimeSpan.Zero.");
        }

        foreach (KeyValuePair<VKAIProviderType, TimeSpan> kvp in transport.ProviderAttemptTimeouts)
        {
            if (kvp.Value <= TimeSpan.Zero)
            {
                failures.Add($"VKAIMEAIOptions.TransportResilience.ProviderAttemptTimeouts[{kvp.Key}] must be greater than TimeSpan.Zero.");
            }
        }

        if (double.IsNaN(transport.BackoffMultiplier) ||
            double.IsInfinity(transport.BackoffMultiplier) ||
            transport.BackoffMultiplier < 1.0)
        {
            failures.Add("VKAIMEAIOptions.TransportResilience.BackoffMultiplier must be finite and at least 1.0.");
        }

        if (transport.MaxTotalAttempts < 1)
        {
            failures.Add("VKAIMEAIOptions.TransportResilience.MaxTotalAttempts must be at least 1.");
        }

        // [CS.07] Documented fallback when root VKAIOptions is omitted in standalone MEAI setups.
        VKAIOptions? aiOptions = _serviceProvider.GetService<VKAIOptions>();
        bool allowNoOp = transport.AllowNoOpResilience || (aiOptions?.AllowNoOpResilience == true);

        if (!allowNoOp)
        {
            IVKResilienceExecutor? executor = _serviceProvider.GetService<IVKResilienceExecutor>();
            if (executor is null || executor.IsNoOp)
            {
                failures.Add(
                    "VK.Blocks.AI.MEAI requires a non-NoOp IVKResilienceExecutor. Register VK.Blocks.Resilience or set AllowNoOpResilience = true.");
            }

            IVKPolicyRegistry? registry = _serviceProvider.GetService<IVKPolicyRegistry>();
            if (registry is null)
            {
                failures.Add(
                    "VK.Blocks.AI.MEAI requires IVKPolicyRegistry to configure outbound transport resilience pipelines.");
            }
        }

        if (options.ProviderSettings.Count > 0)
        {
            HashSet<VKAIProviderType> registeredProviders = _serviceProvider
                .GetServices<IVKMEAIProviderAdapter>()
                .Select(static a => a.Provider)
                .ToHashSet();

            foreach (KeyValuePair<string, VKAIMEAIProviderSettings> entry in options.ProviderSettings)
            {
                if (!registeredProviders.Contains(entry.Value.Provider))
                {
                    failures.Add(
                        $"Configured AI provider '{entry.Key}' ({entry.Value.Provider}) has no registered IVKMEAIProviderAdapter.");
                }
            }
        }

        if (transport.MaxRetries >= 0 && transport.AttemptTimeout > TimeSpan.Zero)
        {
            TimeSpan turnDeadline = aiOptions?.TurnDeadline ?? VKAIConstants.DefaultTurnDeadline;
            long singleConnectionAttempts = (long)transport.MaxRetries + 1;
            double maxRetryDelayMs = transport.MaxRetryDelay >= TimeSpan.Zero
                ? transport.MaxRetryDelay.TotalMilliseconds
                : double.MaxValue;
            double totalBackoffMs = 0;
            for (int retryIndex = 0; retryIndex < transport.MaxRetries; retryIndex++)
            {
                double rawDelayMs = transport.InitialRetryDelay.TotalMilliseconds * Math.Pow(transport.BackoffMultiplier, retryIndex);
                totalBackoffMs += Math.Min(maxRetryDelayMs, rawDelayMs);
            }

            long backoffTicks = double.IsFinite(totalBackoffMs)
                ? (long)Math.Min(TimeSpan.MaxValue.Ticks, totalBackoffMs * TimeSpan.TicksPerMillisecond)
                : TimeSpan.MaxValue.Ticks;

            TimeSpan maxEffectiveAttemptTimeout = transport.AttemptTimeout;
            foreach (TimeSpan overrideTimeout in transport.ProviderAttemptTimeouts.Values)
            {
                if (overrideTimeout > maxEffectiveAttemptTimeout)
                {
                    maxEffectiveAttemptTimeout = overrideTimeout;
                }
            }

            if (((Int128)maxEffectiveAttemptTimeout.Ticks * singleConnectionAttempts) + backoffTicks > turnDeadline.Ticks)
            {
                failures.Add(
                    $"Transport time budget violation: (MaxRetries + 1) * AttemptTimeout + backoff ({singleConnectionAttempts} * {maxEffectiveAttemptTimeout.TotalSeconds:0.###}s + {totalBackoffMs:0}ms) exceeds TurnDeadline ({turnDeadline.TotalSeconds:0.###}s).");
            }
        }

        if (options.ChainSettings.EnableInjectionGuard && _serviceProvider.GetService<IVKInjectionDetector>() is null)
        {
            failures.Add(
                "VKAIMEAIOptions.ChainSettings.EnableInjectionGuard is true, but no IVKInjectionDetector is registered. Enable VKInjectionOptions (AddVKInjection(o => o with { Enabled = true })) or set EnableInjectionGuard = false.");
        }

        if (options.ChainSettings.EnablePrivacy && _serviceProvider.GetService<IVKPrivacyFilter>() is null)
        {
            failures.Add(
                "VKAIMEAIOptions.ChainSettings.EnablePrivacy is true, but no IVKPrivacyFilter is registered. Enable VKPrivacyOptions (AddVKPrivacy(o => o with { Enabled = true })) or set EnablePrivacy = false.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}
