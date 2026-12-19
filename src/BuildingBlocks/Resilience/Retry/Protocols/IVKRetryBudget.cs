namespace VK.Blocks.Resilience;

/// <summary>
/// Defines a retry budget contract to prevent retry storms by capping retries as a fraction of recent traffic.
/// Follows [AP.01].
/// </summary>
public interface IVKRetryBudget
{
    /// <summary>
    /// Attempts to acquire a permit for executing a retry for the specified optional partition key.
    /// </summary>
    bool TryAcquireRetryPermit(string? key = null);

    /// <summary>
    /// Records an incoming primary request for budget accounting for the specified optional partition key.
    /// </summary>
    void RecordRequest(string? key = null);
}
