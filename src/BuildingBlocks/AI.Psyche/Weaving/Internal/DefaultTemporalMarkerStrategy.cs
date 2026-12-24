using System;
using System.Globalization;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche.Weaving.Internal;

/// <summary>
/// Default deterministic strategy for emitting sparse absolute-time markers along the dialogue timeline.
/// Emits a marker before the first message (when configured), when the gap between adjacent messages meets or exceeds
/// <see cref="VKWeavingOptions.TemporalMarkerGapThreshold"/>, or when crossing a calendar day boundary.
/// Uses deterministic absolute timestamps so historical prompt prefixes remain stable for LLM KV-cache reuse.
/// </summary>
internal sealed class DefaultTemporalMarkerStrategy : IVKTemporalMarkerStrategy
{
    public string? FormatMarker(
        DateTimeOffset? previousTimestamp,
        DateTimeOffset currentTimestamp,
        VKWeavingOptions effectiveOptions,
        VKPsycheContext context)
    {
        VKGuard.NotNull(effectiveOptions);
        VKGuard.NotNull(context);

        var timeZone = ResolveTimeZone(effectiveOptions.TemporalMarkerTimeZoneId);
        var currentDisplay = ApplyTimeZone(currentTimestamp, timeZone);

        if (previousTimestamp is null)
        {
            return effectiveOptions.TemporalMarkerBeforeFirstMessage
                ? FormatLine(currentDisplay, effectiveOptions.TemporalMarkerFormat)
                : null;
        }

        var elapsed = currentTimestamp - previousTimestamp.Value;
        bool gapExceeded = elapsed >= effectiveOptions.TemporalMarkerGapThreshold;

        bool dayChanged = false;
        if (effectiveOptions.TemporalMarkerOnDayChange)
        {
            var previousDisplay = ApplyTimeZone(previousTimestamp.Value, timeZone);
            dayChanged = currentDisplay.Date != previousDisplay.Date;
        }

        if (!gapExceeded && !dayChanged)
        {
            return null;
        }

        return FormatLine(currentDisplay, effectiveOptions.TemporalMarkerFormat);
    }

    private static string FormatLine(DateTimeOffset timestamp, string format)
    {
        var effectiveFormat = string.IsNullOrWhiteSpace(format) ? "yyyy-MM-dd HH:mm" : format;
        return $"--- {timestamp.ToString(effectiveFormat, CultureInfo.InvariantCulture)} ---";
    }

    private static TimeZoneInfo? ResolveTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return null;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out var tz) ? tz : null;
    }

    private static DateTimeOffset ApplyTimeZone(DateTimeOffset timestamp, TimeZoneInfo? timeZone)
        => timeZone is null ? timestamp : TimeZoneInfo.ConvertTime(timestamp, timeZone);
}
