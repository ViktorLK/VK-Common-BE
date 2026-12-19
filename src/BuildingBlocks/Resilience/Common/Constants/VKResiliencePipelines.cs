namespace VK.Blocks.Resilience;

/// <summary>
/// Architectural constants defining standard resilience pipeline profile names.
/// Follows [AP.03] and [BB.04].
/// </summary>
public static class VKResiliencePipelines
{
    /// <summary>
    /// Default general-purpose resilience pipeline.
    /// </summary>
    public const string Default = "VK.Resilience.Default";

    /// <summary>
    /// HTTP external outbound call pipeline with transient retry, breaker, and timeout.
    /// </summary>
    public const string Http = "VK.Resilience.Http";

    /// <summary>
    /// Database / Persistence call resilience pipeline.
    /// </summary>
    public const string Database = "VK.Resilience.Database";

    /// <summary>
    /// Cache access resilience pipeline (fast timeout with fallback).
    /// </summary>
    public const string Cache = "VK.Resilience.Cache";
}

