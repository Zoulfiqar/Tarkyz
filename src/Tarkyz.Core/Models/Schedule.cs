using System;
using System.Collections.Generic;

namespace Tarkyz.Core.Models;

/// <summary>Recurring weekly time window(s) during which a rule is active.</summary>
public class Schedule
{
    public List<DayOfWeek> Days { get; set; } = new();

    /// <summary>Local time of day the block starts, e.g. 09:00.</summary>
    public TimeSpan StartTime { get; set; } = new TimeSpan(9, 0, 0);

    /// <summary>Local time of day the block ends, e.g. 18:00. If earlier than StartTime,
    /// the window is treated as spanning midnight.</summary>
    public TimeSpan EndTime { get; set; } = new TimeSpan(18, 0, 0);

    public bool IsActiveAt(DateTime localNow)
    {
        if (!Days.Contains(localNow.DayOfWeek) && !SpansFromPreviousDay(localNow))
            return false;

        var timeOfDay = localNow.TimeOfDay;

        if (StartTime <= EndTime)
        {
            // Same-day window, e.g. 09:00 - 18:00
            return Days.Contains(localNow.DayOfWeek) && timeOfDay >= StartTime && timeOfDay < EndTime;
        }

        // Overnight window, e.g. 22:00 - 06:00
        var isInEveningPart = Days.Contains(localNow.DayOfWeek) && timeOfDay >= StartTime;
        var isInMorningPart = SpansFromPreviousDay(localNow) && timeOfDay < EndTime;
        return isInEveningPart || isInMorningPart;
    }

    private bool SpansFromPreviousDay(DateTime localNow)
    {
        if (StartTime <= EndTime) return false;
        var previousDay = localNow.DayOfWeek == DayOfWeek.Sunday ? DayOfWeek.Saturday : localNow.DayOfWeek - 1;
        return Days.Contains(previousDay);
    }
}
