using System.Globalization;
using System.Text;
using VK.Blocks.Core;

namespace VK.Blocks.Testing;

/// <summary>
/// Aggregates case-level outcomes from an evaluation run and formats a diagnostic report.
/// </summary>
public sealed class VKEvalSummary
{
    /// <summary>
    /// Initializes a new instance of the <see cref="VKEvalSummary"/> class.
    /// </summary>
    /// <param name="suiteName">The name of the evaluation suite.</param>
    /// <param name="results">The ordered case results.</param>
    public VKEvalSummary(string suiteName, IReadOnlyList<VKEvalCaseResult> results)
    {
        SuiteName = VKGuard.NotNullOrWhiteSpace(suiteName);
        Results = VKGuard.NotNull(results);

        TotalCount = results.Count;
        var passed = 0;
        var sumLatency = 0d;

        for (var i = 0; i < results.Count; i++)
        {
            if (results[i].Passed)
            {
                passed++;
            }

            sumLatency += results[i].LatencyMs;
        }

        PassedCount = passed;
        FailedCount = TotalCount - passed;
        PassRate = TotalCount == 0 ? 0d : (double)passed / TotalCount;
        AverageLatencyMs = TotalCount == 0 ? 0d : sumLatency / TotalCount;
        P95LatencyMs = ComputePercentile(results, 0.95d);
    }

    /// <summary>
    /// Gets the name of the evaluation suite.
    /// </summary>
    public string SuiteName { get; }

    /// <summary>
    /// Gets the ordered list of evaluated case results.
    /// </summary>
    public IReadOnlyList<VKEvalCaseResult> Results { get; }

    /// <summary>
    /// Gets the total number of evaluated cases.
    /// </summary>
    public int TotalCount { get; }

    /// <summary>
    /// Gets the number of cases that passed.
    /// </summary>
    public int PassedCount { get; }

    /// <summary>
    /// Gets the number of cases that failed.
    /// </summary>
    public int FailedCount { get; }

    /// <summary>
    /// Gets the overall pass rate in the range [0.0, 1.0].
    /// </summary>
    public double PassRate { get; }

    /// <summary>
    /// Gets the mean latency across all cases in milliseconds.
    /// </summary>
    public double AverageLatencyMs { get; }

    /// <summary>
    /// Gets the 95th-percentile latency across all cases in milliseconds.
    /// </summary>
    public double P95LatencyMs { get; }

    /// <summary>
    /// Computes the pass rate for a specific dimension recorded on case results.
    /// </summary>
    /// <param name="dimension">The dimension key.</param>
    /// <returns>The pass rate in [0.0, 1.0], or 0.0 if no cases recorded the dimension.</returns>
    public double GetDimensionPassRate(string dimension)
    {
        VKGuard.NotNullOrWhiteSpace(dimension);

        var total = 0;
        var passed = 0;

        for (var i = 0; i < Results.Count; i++)
        {
            var dims = Results[i].Dimensions;
            if (dims is not null && dims.TryGetValue(dimension, out var ok))
            {
                total++;
                if (ok)
                {
                    passed++;
                }
            }
        }

        return total == 0 ? 0d : (double)passed / total;
    }

    /// <summary>
    /// Formats a human-readable summary and failure breakdown for test output.
    /// </summary>
    public string FormatReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"=== Eval Summary: {SuiteName} ==="));
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Total: {TotalCount} | Passed: {PassedCount} | Failed: {FailedCount} | PassRate: {PassRate:P1}"));
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Latency: avg={AverageLatencyMs:F0}ms | p95={P95LatencyMs:F0}ms"));

        var dimensionKeys = CollectDimensionKeys();
        if (dimensionKeys.Count > 0)
        {
            sb.Append("Dimensions:");
            foreach (var key in dimensionKeys)
            {
                var rate = GetDimensionPassRate(key);
                sb.Append(string.Create(CultureInfo.InvariantCulture, $" {key}={rate:P1}"));
            }
            sb.AppendLine();
        }

        if (FailedCount > 0)
        {
            sb.AppendLine("Failures:");
            for (var i = 0; i < Results.Count; i++)
            {
                var r = Results[i];
                if (!r.Passed)
                {
                    sb.AppendLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"  - [{r.CaseId}] ({r.LatencyMs:F0}ms) {r.FailureReason} {r.Details}"));
                }
            }
        }

        return sb.ToString();
    }

    private List<string> CollectDimensionKeys()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ordered = new List<string>();

        for (var i = 0; i < Results.Count; i++)
        {
            var dims = Results[i].Dimensions;
            if (dims is null)
            {
                continue;
            }

            foreach (var key in dims.Keys)
            {
                if (seen.Add(key))
                {
                    ordered.Add(key);
                }
            }
        }

        return ordered;
    }

    private static double ComputePercentile(IReadOnlyList<VKEvalCaseResult> results, double percentile)
    {
        if (results.Count == 0)
        {
            return 0d;
        }

        var latencies = new double[results.Count];
        for (var i = 0; i < results.Count; i++)
        {
            latencies[i] = results[i].LatencyMs;
        }

        Array.Sort(latencies);
        var index = (int)Math.Ceiling(percentile * latencies.Length) - 1;
        index = Math.Clamp(index, 0, latencies.Length - 1);
        return latencies[index];
    }
}
