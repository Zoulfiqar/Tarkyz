using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Tarkyz.Core.Stats;

/// <summary>
/// How many times a blocked site was tried, day by day (yyyy-MM-dd → count). Only numbers:
/// which site it was never gets here.
/// </summary>
public static class AttemptLog
{
    public const int DaysKept = 30;
    /// <summary>Nobody tries this often: past it, something is misbehaving.</summary>
    public const int MostPerDay = 9999;

    /// <summary>One more today; days too old are forgotten.</summary>
    public static void Add(Dictionary<string, int> days, DateTime today)
    {
        var key = Key(today);
        days[key] = Math.Clamp(days.GetValueOrDefault(key) + 1, 1, MostPerDay);
        var oldest = Key(today.AddDays(-DaysKept));
        foreach (var old in days.Keys.Where(d => string.CompareOrdinal(d, oldest) <= 0).ToList()) days.Remove(old);
    }

    public static int Sum(IReadOnlyDictionary<string, int> days, IEnumerable<DateTime> wanted) =>
        wanted.Sum(day => Math.Clamp(days.GetValueOrDefault(Key(day)), 0, MostPerDay));

    private static string Key(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
