using System;
using System.Threading;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Capture.Internal;

/// <summary>
/// Thread-safe runtime state tracking queue depth, high watermark, dropped count, and consecutive write failures for health checks and telemetry.
/// </summary>
internal sealed class VestigeRuntimeHealthState(VKAICaptureOptions options)
{
    private readonly int _queueCapacity = Math.Max(1, VKGuard.NotNull(options).QueueCapacity);
    private long _currentDepth;
    private long _highWatermark;
    private long _totalDropped;
    private int _consecutiveWriteFailures;

    public int QueueCapacity => _queueCapacity;
    public long CurrentDepth => Math.Max(0, Volatile.Read(ref _currentDepth));
    public long HighWatermark => Volatile.Read(ref _highWatermark);
    public long TotalDropped => Volatile.Read(ref _totalDropped);
    public int ConsecutiveWriteFailures => Volatile.Read(ref _consecutiveWriteFailures);
    public double QueueUtilization => Math.Clamp((double)CurrentDepth / _queueCapacity, 0.0, 1.0);

    public void OnEnqueued()
    {
        long depth = Interlocked.Increment(ref _currentDepth);
        long currentMax = Volatile.Read(ref _highWatermark);
        while (depth > currentMax)
        {
            long prev = Interlocked.CompareExchange(ref _highWatermark, depth, currentMax);
            if (prev == currentMax)
            {
                break;
            }

            currentMax = prev;
        }
    }

    public void OnDequeued(int count)
    {
        if (count <= 0)
        {
            return;
        }

        long remaining = Interlocked.Add(ref _currentDepth, -count);
        if (remaining < 0)
        {
            Interlocked.Exchange(ref _currentDepth, 0);
        }
    }

    public void OnDropped() => Interlocked.Increment(ref _totalDropped);

    public void OnWriteSucceeded() => Interlocked.Exchange(ref _consecutiveWriteFailures, 0);

    public void OnWriteFailed() => Interlocked.Increment(ref _consecutiveWriteFailures);
}
