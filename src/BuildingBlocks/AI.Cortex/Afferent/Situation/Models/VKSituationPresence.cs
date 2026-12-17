using System;
using System.Collections.Generic;
using VK.Blocks.AI.Cortex.Situation.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain aggregate root representing an agent's situational presence configuration,
/// business rules, prompt weaving coordinates, and ambient telemetry.
/// Persisted via <see cref="IVKSituationRepository"/> and hot-configurable via Admin UI.
/// Mirrors the architectural structure and philosophy of <see cref="VKProfilePresence"/>.
/// Follows AP.01, AP.03, and CS.08.
/// </summary>
public sealed class VKSituationPresence : VKAggregateRoot<VKSituationId> // [AP.01] sealed
{
    // ==========================================
    // 1. Persisted Scheduling & Business Rules
    // ==========================================

    /// <summary>
    /// Gets the persisted active timezone ID (e.g., "Asia/Tokyo", "UTC").
    /// </summary>
    public string? TimeZoneId { get; private set; }

    /// <summary>
    /// Gets the business hour start (hour of day, 0-23).
    /// </summary>
    public int BusinessHoursStartHour { get; private set; } = SituationConstants.Defaults.BusinessHoursStartHour;

    /// <summary>
    /// Gets the business hour end (hour of day, 0-23).
    /// </summary>
    public int BusinessHoursEndHour { get; private set; } = SituationConstants.Defaults.BusinessHoursEndHour;

    // ==========================================
    // 2. Persisted Prompt Weaving Toggles
    // ==========================================

    /// <summary>
    /// Gets whether to inject business hours into prompt when temporal grounding is active.
    /// </summary>
    public bool IncludeBusinessHours { get; private set; } = true;

    /// <summary>
    /// Gets whether to inject idle duration into prompt when available.
    /// </summary>
    public bool IncludeIdleTime { get; private set; } = true;

    /// <summary>
    /// Gets whether to inject day of week into prompt when temporal grounding is active.
    /// </summary>
    public bool IncludeDayOfWeek { get; private set; } = true;

    // ==========================================
    // 3. Persisted Prompt Layout Coordinates & Token Budget
    // ==========================================

    /// <summary>
    /// Gets the layout coordinates and placement rules for this situational presence.
    /// </summary>
    public VKPromptCoordinates Coordinates { get; private set; }

    /// <summary>
    /// Gets the precalculated or estimated token count for this situational presence.
    /// </summary>
    public int TokenCount { get; private set; } = 0;

    // ==========================================
    // 4. Per-Turn Dynamic Telemetry & Computations
    // ==========================================

    /// <summary>
    /// Gets the runtime calculated current timestamp in the active timezone.
    /// </summary>
    public DateTimeOffset? CurrentTime { get; private set; }

    /// <summary>
    /// Gets whether the current time falls within standard business hours.
    /// </summary>
    public bool? IsBusinessHours { get; private set; }

    /// <summary>
    /// Gets the current day of the week.
    /// </summary>
    public DayOfWeek? DayOfWeek { get; private set; }

    /// <summary>
    /// Gets the idle duration since the last interaction in this session, if any.
    /// </summary>
    public TimeSpan? IdleTimeSinceLastInteraction { get; private set; }

    /// <summary>
    /// Gets the ambient client telemetry (channel, location, noise, capabilities) for this turn.
    /// Internal to VK.Blocks.AI.Cortex; not mapped to persistent storage.
    /// </summary>
    internal VKSituationTelemetry? Telemetry { get; private set; }

    // ==========================================
    // Constructor (Private per DDD)
    // ==========================================

    private VKSituationPresence(
        VKSituationId id,
        string? timeZoneId,
        int businessHoursStartHour,
        int businessHoursEndHour,
        bool includeBusinessHours,
        bool includeIdleTime,
        bool includeDayOfWeek,
        VKPromptCoordinates coordinates,
        int tokenCount) : base(id)
    {
        TimeZoneId = timeZoneId;
        BusinessHoursStartHour = businessHoursStartHour;
        BusinessHoursEndHour = businessHoursEndHour;
        IncludeBusinessHours = includeBusinessHours;
        IncludeIdleTime = includeIdleTime;
        IncludeDayOfWeek = includeDayOfWeek;
        Coordinates = coordinates;
        TokenCount = tokenCount;
    }

    // ==========================================
    // Factory Methods
    // ==========================================

    /// <summary>
    /// Creates a new situational presence aggregate root.
    /// </summary>
    public static VKResult<VKSituationPresence> Create(
        VKSituationId id,
        string? timeZoneId = null,
        int businessHoursStartHour = SituationConstants.Defaults.BusinessHoursStartHour,
        int businessHoursEndHour = SituationConstants.Defaults.BusinessHoursEndHour,
        bool includeBusinessHours = true,
        bool includeIdleTime = true,
        bool includeDayOfWeek = true,
        VKPromptCoordinates? coordinates = null,
        int tokenCount = 0)
    {
        VKGuard.NotDefault(id); // [AP.01]
        VKGuard.InRange(businessHoursStartHour, 0, 23, nameof(businessHoursStartHour)); // [AP.01]
        VKGuard.InRange(businessHoursEndHour, 0, 23, nameof(businessHoursEndHour)); // [AP.01]

        var presence = new VKSituationPresence(
            id,
            timeZoneId,
            businessHoursStartHour,
            businessHoursEndHour,
            includeBusinessHours,
            includeIdleTime,
            includeDayOfWeek,
            coordinates ?? VKPromptCoordinates.Default,
            Math.Max(0, tokenCount));

        return VKResult.Success(presence); // [CS.01]
    }

    /// <summary>
    /// Rehydration factory used exclusively by persistence mappers to restore persisted state without side effects.
    /// </summary>
    internal static VKSituationPresence Rehydrate(
        VKSituationId id,
        string? timeZoneId,
        int businessHoursStartHour,
        int businessHoursEndHour,
        bool includeBusinessHours,
        bool includeIdleTime,
        bool includeDayOfWeek,
        VKPromptCoordinates coordinates,
        int tokenCount = 0)
    {
        return new VKSituationPresence(
            id,
            timeZoneId,
            businessHoursStartHour,
            businessHoursEndHour,
            includeBusinessHours,
            includeIdleTime,
            includeDayOfWeek,
            coordinates,
            tokenCount);
    }

    // ==========================================
    // Behavioral & Mutating Methods
    // ==========================================

    /// <summary>
    /// Updates the scheduling and business hour parameters.
    /// </summary>
    public VKResult UpdateSchedule(string? timeZoneId, int startHour, int endHour)
    {
        VKGuard.InRange(startHour, 0, 23, nameof(startHour)); // [AP.01]
        VKGuard.InRange(endHour, 0, 23, nameof(endHour)); // [AP.01]

        TimeZoneId = timeZoneId;
        BusinessHoursStartHour = startHour;
        BusinessHoursEndHour = endHour;
        return VKResult.Success();
    }

    /// <summary>
    /// Updates the prompt weaving toggle flags.
    /// </summary>
    public VKResult UpdateToggles(bool includeBusinessHours, bool includeIdleTime, bool includeDayOfWeek)
    {
        IncludeBusinessHours = includeBusinessHours;
        IncludeIdleTime = includeIdleTime;
        IncludeDayOfWeek = includeDayOfWeek;
        return VKResult.Success();
    }

    /// <summary>
    /// Updates the prompt layout placement coordinates.
    /// </summary>
    public VKResult UpdateCoordinates(VKPromptCoordinates coordinates)
    {
        Coordinates = VKGuard.NotNull(coordinates);
        return VKResult.Success();
    }

    /// <summary>
    /// Updates the prompt layout placement coordinates via granular properties.
    /// </summary>
    public VKResult UpdateCoordinates(VKPromptRelativeDepth relativeDepth, int depthPriority, string? tagName = null)
    {
        VKGuard.InRange(depthPriority, 0, 999, nameof(depthPriority)); // [AP.01]

        Coordinates = Coordinates with
        {
            RelativeDepth = relativeDepth,
            DepthPriority = depthPriority,
            TagName = tagName
        };
        return VKResult.Success();
    }

    /// <summary>
    /// Updates the precalculated token count for this situational presence.
    /// </summary>
    public VKResult UpdateTokenCount(int tokenCount)
    {
        TokenCount = Math.Max(0, tokenCount);
        return VKResult.Success();
    }

    /// <summary>
    /// Automatically syncs a newly detected client timezone if changed.
    /// </summary>
    public void AutoSyncDetectedTimeZone(string? detectedTimeZone)
    {
        if (!string.IsNullOrWhiteSpace(detectedTimeZone) && TimeZoneId != detectedTimeZone)
        {
            TimeZoneId = detectedTimeZone;
        }
    }

    /// <summary>
    /// Evaluates per-turn dynamic spatio-temporal facts and merges request telemetry.
    /// </summary>
    public void EvaluateTurn(
        DateTimeOffset now,
        VKSituationTelemetry? telemetry = null,
        DateTimeOffset? lastActivityAt = null)
    {
        if (!string.IsNullOrWhiteSpace(telemetry?.TimeZoneId))
        {
            AutoSyncDetectedTimeZone(telemetry.TimeZoneId);
        }

        if (!string.IsNullOrWhiteSpace(TimeZoneId))
        {
            var localTime = ResolveLocalTime(now, TimeZoneId);
            CurrentTime = localTime;
            DayOfWeek = localTime.DayOfWeek;

            bool isWeekend = DayOfWeek is System.DayOfWeek.Saturday or System.DayOfWeek.Sunday;
            bool isWithinHours = BusinessHoursStartHour <= BusinessHoursEndHour
                ? (localTime.Hour >= BusinessHoursStartHour && localTime.Hour < BusinessHoursEndHour)
                : (localTime.Hour >= BusinessHoursStartHour || localTime.Hour < BusinessHoursEndHour);
            IsBusinessHours = !isWeekend && isWithinHours;

            if (lastActivityAt.HasValue)
            {
                var idle = now - lastActivityAt.Value;
                IdleTimeSinceLastInteraction = idle < TimeSpan.Zero ? TimeSpan.Zero : idle;
            }
            else
            {
                IdleTimeSinceLastInteraction = null;
            }
        }
        else
        {
            CurrentTime = null;
            DayOfWeek = null;
            IsBusinessHours = null;
            IdleTimeSinceLastInteraction = null;
        }

        if (telemetry != null)
        {
            Telemetry = telemetry;
        }
    }

    private static DateTimeOffset ResolveLocalTime(DateTimeOffset utcNow, string timeZoneId)
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return TimeZoneInfo.ConvertTime(utcNow, tz);
        }
        catch
        {
            return utcNow;
        }
    }
}
