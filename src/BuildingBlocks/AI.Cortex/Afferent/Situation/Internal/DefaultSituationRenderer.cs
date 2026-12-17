using System;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Situation.Internal;

/// <summary>
/// Default implementation of <see cref="IVKSituationRenderer"/>.
/// Formats <see cref="VKSituationPresence"/> into structured, self-descriptive XML prompt facts.
/// Follows AP.01 (sealed class default) and CS.04 (Span/ValueStringBuilder stack allocation).
/// Mirrors DefaultProfileRenderer architecture with zero managed heap allocations.
/// </summary>
internal sealed class DefaultSituationRenderer : IVKSituationRenderer // [AP.01] sealed
{
    public string? Render(VKSituationPresence situation)
    {
        VKGuard.NotNull(situation); // [AP.01]

        Span<char> initialBuffer = stackalloc char[1024]; // [CS.04]
        using var sb = new VKValueStringBuilder(initialBuffer);

        // 1. Temporal Grounding (rendered only when CurrentTime is present)
        if (situation.CurrentTime.HasValue)
        {
            sb.Append('<');
            sb.Append(SituationConstants.XmlTags.Temporal);
            sb.Append(" current_time=\"");
            sb.Append(situation.CurrentTime.Value.ToString("yyyy-MM-dd HH:mm:ss zzz"));

            if (!string.IsNullOrWhiteSpace(situation.TimeZoneId))
            {
                sb.Append("\" timezone=\"");
                sb.Append(situation.TimeZoneId);
            }

            if (situation.IncludeDayOfWeek && situation.DayOfWeek.HasValue)
            {
                sb.Append("\" day_of_week=\"");
                sb.Append(situation.DayOfWeek.Value.ToString());
            }

            if (situation.IncludeBusinessHours && situation.IsBusinessHours.HasValue)
            {
                sb.Append("\" is_business_hours=\"");
                sb.Append(situation.IsBusinessHours.Value ? "true" : "false");
            }

            if (situation.IncludeIdleTime && situation.IdleTimeSinceLastInteraction.HasValue)
            {
                var idle = situation.IdleTimeSinceLastInteraction.Value;
                string idleText = FormatDuration(idle);

                sb.Append("\" time_since_last_interaction=\"");
                sb.Append(idleText);
            }

            sb.AppendLine("\" />");
        }

        // 2. Client Channel Grounding (rendered only when channel or capabilities provided)
        var telemetry = situation.Telemetry;
        if (!string.IsNullOrWhiteSpace(telemetry?.Channel) || (telemetry?.ClientCapabilities != null && telemetry.ClientCapabilities.Count > 0))
        {
            sb.Append('<');
            sb.Append(SituationConstants.XmlTags.Client);
            if (!string.IsNullOrWhiteSpace(telemetry.Channel))
            {
                sb.Append(" channel=\"");
                sb.Append(telemetry.Channel);
                sb.Append('\"');
            }
            if (telemetry.ClientCapabilities != null && telemetry.ClientCapabilities.Count > 0)
            {
                sb.Append(" capabilities=\"");
                sb.Append(string.Join(",", telemetry.ClientCapabilities));
                sb.Append('\"');
            }
            sb.AppendLine(" />");
        }

        // 3. Physical & Sensory Grounding (rendered only when physical facts provided)
        if (!string.IsNullOrWhiteSpace(telemetry?.Location) || !string.IsNullOrWhiteSpace(telemetry?.AmbientNoiseLevel) || (telemetry?.EnvironmentTags != null && telemetry.EnvironmentTags.Count > 0))
        {
            sb.Append('<');
            sb.Append(SituationConstants.XmlTags.Environment);
            if (!string.IsNullOrWhiteSpace(telemetry.Location))
            {
                sb.Append(" location=\"");
                sb.Append(telemetry.Location);
                sb.Append('\"');
            }
            if (!string.IsNullOrWhiteSpace(telemetry.AmbientNoiseLevel))
            {
                sb.Append(" noise=\"");
                sb.Append(telemetry.AmbientNoiseLevel);
                sb.Append('\"');
            }
            if (telemetry.EnvironmentTags != null && telemetry.EnvironmentTags.Count > 0)
            {
                sb.Append(" tags=\"");
                sb.Append(string.Join(",", telemetry.EnvironmentTags));
                sb.Append('\"');
            }
            sb.AppendLine(" />");
        }

        if (sb.Length == 0)
        {
            return null;
        }

        return sb.ToString().Trim();
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalDays >= 1)
        {
            int days = (int)duration.TotalDays;
            return days == 1 ? "1 day" : $"{days} days";
        }
        if (duration.TotalHours >= 1)
        {
            int hours = (int)duration.TotalHours;
            return hours == 1 ? "1 hour" : $"{hours} hours";
        }
        if (duration.TotalMinutes >= 1)
        {
            int minutes = (int)duration.TotalMinutes;
            return minutes == 1 ? "1 minute" : $"{minutes} minutes";
        }
        int seconds = (int)duration.TotalSeconds;
        return seconds <= 1 ? "1 second" : $"{seconds} seconds";
    }
}
