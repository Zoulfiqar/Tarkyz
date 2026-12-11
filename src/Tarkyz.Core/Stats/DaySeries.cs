using System;

namespace Tarkyz.Core.Stats;

/// <summary>How a day went, for the series of days held.</summary>
public enum DayOutcome
{
    /// <summary>The PC was not used: the day neither counts nor breaks the series.</summary>
    Unused,
    Held,
    /// <summary>An emergency unlock, or the screen-time limit passed.</summary>
    Broken
}

/// <summary>Days held in a row. Pure arithmetic over a judge, so that it can be tested.</summary>
public static class DaySeries
{
    /// <summary>
    /// Full days held in a row, up to yesterday. Today is not over yet, so it only counts
    /// against: a day broken today brings the series back to zero at once.
    /// </summary>
    public static int Current(DateTime today, Func<DateTime, DayOutcome> judge, int daysBack = 60)
    {
        today = today.Date;
        if (judge(today) == DayOutcome.Broken) return 0;

        var count = 0;
        for (var i = 1; i <= daysBack; i++)
        {
            switch (judge(today.AddDays(-i)))
            {
                case DayOutcome.Held: count++; break;
                case DayOutcome.Broken: return count;
            }
        }
        return count;
    }

    /// <summary>The longest series among the full days looked at (today excluded).</summary>
    public static int Longest(DateTime today, Func<DateTime, DayOutcome> judge, int daysBack = 60)
    {
        today = today.Date;
        int best = 0, run = 0;
        for (var i = daysBack; i >= 1; i--)
        {
            switch (judge(today.AddDays(-i)))
            {
                case DayOutcome.Held: run++; best = Math.Max(best, run); break;
                case DayOutcome.Broken: run = 0; break;
            }
        }
        return best;
    }
}