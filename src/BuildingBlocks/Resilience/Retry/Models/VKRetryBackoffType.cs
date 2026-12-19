namespace VK.Blocks.Resilience;

/// <summary>
/// Defines the backoff delay calculation strategy used between retry attempts.
/// Follows [AP.01].
/// </summary>
public enum VKRetryBackoffType : byte
{
    /// <summary>
    /// Exponentially increases delay between attempts using the configured multiplier.
    /// </summary>
    Exponential = 0,

    /// <summary>
    /// Uses a fixed constant delay between attempts.
    /// </summary>
    Constant = 1,

    /// <summary>
    /// Linearly increases delay proportionally to the attempt number.
    /// </summary>
    Linear = 2,

    /// <summary>
    /// Uses AWS-style decorrelated jitter bounded by the configured maximum delay.
    /// </summary>
    DecorrelatedJitter = 3
}
