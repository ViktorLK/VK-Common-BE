namespace VK.Blocks.BackgroundJobs;

/// <summary>
/// Lifecycle states for background jobs.
/// </summary>
public enum VKJobState : byte
{
    Enqueued = 0,
    Processing = 1,
    Succeeded = 2,
    Failed = 3,
    Deleted = 4,
    DeadLetter = 5
}
