using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Persistence writer port for batched audit record and payload storage.
/// </summary>
public interface IVKAIAuditWriter
{
    Task<VKResult> WriteBatchAsync(
        IReadOnlyList<VKAIAuditRecord> records,
        IReadOnlyList<VKAIAuditPayload> payloads,
        CancellationToken cancellationToken = default);

    Task<VKResult<int>> DeleteExpiredBatchAsync(
        DateTimeOffset cutoffUtc,
        int batchSize,
        bool payloadsOnly,
        CancellationToken cancellationToken = default);
}
