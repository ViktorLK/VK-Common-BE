namespace VK.Blocks.BackgroundJobs;

/// <summary>
/// Priority queue classification for background jobs.
/// </summary>
public enum VKJobPriority : byte
{
    Critical = 0,
    Default = 1,
    Low = 2
}
