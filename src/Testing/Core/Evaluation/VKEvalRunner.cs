using System.Diagnostics;
using VK.Blocks.Core;

namespace VK.Blocks.Testing;

/// <summary>
/// Executes evaluation cases with bounded concurrency, preserving case order and capturing exceptions as failures.
/// </summary>
public static class VKEvalRunner
{
    /// <summary>
    /// Runs an evaluation suite over <paramref name="cases"/> using <paramref name="evaluator"/>.
    /// </summary>
    /// <typeparam name="TCase">The evaluation case type.</typeparam>
    /// <param name="suiteName">The suite name used in the resulting <see cref="VKEvalSummary"/>.</param>
    /// <param name="cases">The cases to evaluate.</param>
    /// <param name="getCaseId">Delegate returning a stable identifier for each case.</param>
    /// <param name="evaluator">Delegate that evaluates a single case and returns its result.</param>
    /// <param name="maxConcurrency">Maximum number of concurrent case evaluations.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An aggregated <see cref="VKEvalSummary"/>.</returns>
    public static async Task<VKEvalSummary> RunAsync<TCase>(
        string suiteName,
        IReadOnlyList<TCase> cases,
        Func<TCase, string> getCaseId,
        Func<TCase, CancellationToken, ValueTask<VKEvalCaseResult>> evaluator,
        int maxConcurrency = 4,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(suiteName);
        VKGuard.NotNull(cases);
        VKGuard.NotNull(getCaseId);
        VKGuard.NotNull(evaluator);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxConcurrency, 0);

        if (cases.Count == 0)
        {
            return new VKEvalSummary(suiteName, []);
        }

        var results = new VKEvalCaseResult[cases.Count];
        using var semaphore = new SemaphoreSlim(maxConcurrency, maxConcurrency);

        var tasks = new Task[cases.Count];
        for (var i = 0; i < cases.Count; i++)
        {
            var index = i;
            var evalCase = cases[index];
            tasks[index] = EvaluateSingleAsync(
                index,
                evalCase,
                getCaseId,
                evaluator,
                semaphore,
                results,
                cancellationToken);
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return new VKEvalSummary(suiteName, results);
    }

    private static async Task EvaluateSingleAsync<TCase>(
        int index,
        TCase evalCase,
        Func<TCase, string> getCaseId,
        Func<TCase, CancellationToken, ValueTask<VKEvalCaseResult>> evaluator,
        SemaphoreSlim semaphore,
        VKEvalCaseResult[] results,
        CancellationToken cancellationToken)
    {
        await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        var startTimestamp = Stopwatch.GetTimestamp();
        try
        {
            var result = await evaluator(evalCase, cancellationToken).ConfigureAwait(false);
            results[index] = result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
            results[index] = new VKEvalCaseResult
            {
                CaseId = getCaseId(evalCase),
                Passed = false,
                LatencyMs = elapsedMs,
                FailureReason = $"Unhandled exception ({ex.GetType().Name}): {ex.Message}"
            };
        }
        finally
        {
            semaphore.Release();
        }
    }
}
