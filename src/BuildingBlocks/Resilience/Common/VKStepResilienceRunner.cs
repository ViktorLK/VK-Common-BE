using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.Resilience;

/// <summary>
/// Industrial runner that encapsulates Timeout, Circuit Breaker, Retry, and graceful fallback
/// into a single seamless, zero-allocation pipeline execution.
/// Follows [AP.01], [CS.01], [CS.03], [OR.03].
/// </summary>
public static class VKStepResilienceRunner
{
    /// <summary>
    /// Executes the specified action through <see cref="IVKResilienceExecutor"/> using the policy's configured profile.
    /// Recommended modern execution path.
    /// </summary>
    public static async Task<VKResult<T>> ExecuteWithResilienceAsync<T>(
        this VKStepResiliencePolicy policy,
        Func<CancellationToken, Task<VKResult<T>>> action,
        IVKResilienceExecutor resilienceExecutor,
        CancellationToken cancellationToken)
    {
        VKGuard.NotNull(policy);
        VKGuard.NotNull(action);
        VKGuard.NotNull(resilienceExecutor);
        return await resilienceExecutor.ExecuteResultAsync(
            policy.ProfileName,
            action,
            cancellationToken).ConfigureAwait(false);
    }
}
