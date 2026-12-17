using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Vestige.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Capture.Internal;

/// <summary>
/// Provided-tier <see cref="IVKAIAuditSink"/> enforcing capture levels, payload bounds, and non-blocking bounded queuing ([VST-01], [VST-02]).
/// </summary>
internal sealed class VestigeAuditSink(
    VestigeAuditChannel channel,
    VestigeRuntimeHealthState healthState,
    IVKAIAuditLevelResolver levelResolver,
    VKAICaptureOptions captureOptions,
    VKAILevelsOptions levelsOptions,
    TimeProvider timeProvider,
    ILogger<VestigeAuditSink> logger,
    IVKAIAuditRedactor? redactor = null,
    VKAIRetentionOptions? retentionOptions = null) : IVKAIAuditSink
{
    private readonly VestigeAuditChannel _channel = VKGuard.NotNull(channel);
    private readonly VestigeRuntimeHealthState _healthState = VKGuard.NotNull(healthState);
    private readonly IVKAIAuditLevelResolver _levelResolver = VKGuard.NotNull(levelResolver);
    private readonly VKAICaptureOptions _captureOptions = VKGuard.NotNull(captureOptions);
    private readonly VKAILevelsOptions _levelsOptions = VKGuard.NotNull(levelsOptions);
    private readonly TimeProvider _timeProvider = VKGuard.NotNull(timeProvider);
    private readonly ILogger<VestigeAuditSink> _logger = VKGuard.NotNull(logger);
    private readonly IVKAIAuditRedactor? _redactor = redactor;
    private readonly VKAIRetentionOptions? _retentionOptions = retentionOptions;

    public ValueTask<VKResult> EnqueueAsync(
        VKAIAuditRecord record,
        VKAIAuditPayload? payload = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(record);

        if (!_captureOptions.Enabled || _levelResolver.ShouldSkip(record))
        {
            return ValueTask.FromResult(VKResult.Success());
        }

        var effectiveLevel = _levelResolver.ResolveLevel(record);
        DateTimeOffset? recordExpiresAt = record.ExpiresAt;
        if (recordExpiresAt is null && _retentionOptions is { Enabled: true })
        {
            var baseTime = record.CreatedAt == default ? _timeProvider.GetUtcNow() : record.CreatedAt;
            recordExpiresAt = baseTime.AddDays(_retentionOptions.MetadataTtlDays);
        }

        VKAIAuditPayload? effectivePayload = null;
        VKAIAuditRecord effectiveRecord = record with
        {
            CaptureLevel = effectiveLevel,
            HasPayload = false,
            PayloadRefId = null,
            ExpiresAt = recordExpiresAt
        };

        if (effectiveLevel != VKAIAuditCaptureLevel.Metadata && payload is not null)
        {
            var candidatePayload = TruncateIfNeeded(payload, _levelsOptions.MaxPayloadBytes);

            if (effectiveLevel == VKAIAuditCaptureLevel.Redacted)
            {
                if (_redactor is null)
                {
                    AIVestigeDiagnostics.RecordRedactionFailed(VKAIVestigeErrors.RedactionFailed.Code);
                    _logger.RedactionFailed(effectiveRecord.AuditId, VKAIVestigeErrors.RedactionFailed.Code, AIVestigeDiagnostics.GetTraceId());
                    candidatePayload = null;
                }
                else
                {
                    var redactedResult = _redactor.Redact(candidatePayload);
                    if (redactedResult.IsFailure)
                    {
                        AIVestigeDiagnostics.RecordRedactionFailed(redactedResult.FirstError.Code);
                        _logger.RedactionFailed(effectiveRecord.AuditId, redactedResult.FirstError.Code, AIVestigeDiagnostics.GetTraceId());
                        candidatePayload = null;
                    }
                    else
                    {
                        candidatePayload = redactedResult.Value;
                    }
                }
            }

            if (candidatePayload is not null)
            {
                if (candidatePayload.ExpiresAt is null && _retentionOptions is { Enabled: true })
                {
                    var baseTime = record.CreatedAt == default ? _timeProvider.GetUtcNow() : record.CreatedAt;
                    candidatePayload = candidatePayload with { ExpiresAt = baseTime.AddDays(_retentionOptions.PayloadTtlDays) };
                }

                effectivePayload = candidatePayload;
                effectiveRecord = effectiveRecord with
                {
                    HasPayload = true,
                    PayloadRefId = effectivePayload.PayloadRefId
                };
            }
        }

        if (_channel.TryWrite(new VestigeAuditEnvelope(effectiveRecord, effectivePayload)))
        {
            _healthState.OnEnqueued();
            AIVestigeDiagnostics.RecordEnqueued(effectiveRecord.Origin, effectiveRecord.RecordKind, effectiveLevel);
            AIVestigeDiagnostics.RecordQueueUtilization(_healthState.QueueUtilization);
            return ValueTask.FromResult(VKResult.Success());
        }

        _healthState.OnDropped();
        string dropPolicy = _captureOptions.DropOldestOnFull ? "DropOldest" : "DropWrite";
        AIVestigeDiagnostics.RecordDropped(dropPolicy);
        AIVestigeDiagnostics.RecordQueueUtilization(_healthState.QueueUtilization);
        _logger.QueueSaturated(effectiveRecord.AuditId, dropPolicy, AIVestigeDiagnostics.GetTraceId());

        return _captureOptions.FailClosedOnError
            ? ValueTask.FromResult(VKResult.Failure(VKAIVestigeErrors.QueueFull))
            : ValueTask.FromResult(VKResult.Success());
    }

    private static VKAIAuditPayload TruncateIfNeeded(VKAIAuditPayload payload, int maxChars)
    {
        bool truncated = payload.IsTruncated;
        string? req = TruncateString(payload.RequestPayload, maxChars, ref truncated);
        string? res = TruncateString(payload.ResponsePayload, maxChars, ref truncated);
        string? tool = TruncateString(payload.ToolPayload, maxChars, ref truncated);
        string? guard = TruncateString(payload.GuardrailDetail, maxChars, ref truncated);

        if (!truncated && ReferenceEquals(req, payload.RequestPayload) && ReferenceEquals(res, payload.ResponsePayload))
        {
            return payload;
        }

        return payload with
        {
            RequestPayload = req,
            ResponsePayload = res,
            ToolPayload = tool,
            GuardrailDetail = guard,
            IsTruncated = truncated
        };
    }

    private static string? TruncateString(string? value, int maxChars, ref bool truncated)
    {
        if (value is null || value.Length <= maxChars)
        {
            return value;
        }

        truncated = true;
        return value[..maxChars];
    }
}
