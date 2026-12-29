using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Tarkyz.Core.Stats;

namespace Tarkyz.UI;

/// <summary>
/// The series of days held: the PC was used, with no emergency unlock and within the
/// screen-time limit, if there is one. Kept in %LocalAppData%\Tarkyz\jours-tenus.json,
/// on this PC only: the days broken by an unlock, and the best series ever reached.
/// It is there to encourage, not to lock anything, so a file the user can edit is fine.
/// </summary>
public static class DaysHeld
{
    private const int DaysKept = 60;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "jours-tenus.json");

    private sealed class Saved
    {
        public List<DateTime> Unlocks { get; set; } = new();
        public int Record { get; set; }
    }

    private static Saved? _saved;
    private static Saved Data => _saved ??= Load() ?? new Saved();

    public static event Action? Changed;

    /// <summary>For the browser bridge: what the app last saved. An unreadable file changes nothing.</summary>
    public static void Reload()
    {
        if (Load() is { } saved) _saved = saved;
    }

    /// <summary>Full days held in a row, up to yesterday; zero as soon as today is broken.</summary>
    public static int Current => DaySeries.Current(DateTime.Today, Judge, DaysKept);

    /// <summary>The best series reached, kept even once the days themselves are forgotten.</summary>
    public static int Record
    {
        get
        {
            var best = Math.Max(DaySeries.Longest(DateTime.Today, Judge, DaysKept), Current);
            if (best <= Data.Record) return Data.Record;
            Data.Record = best;
            Save();
            return best;
        }
    }

    /// <summary>Is today already broken? Then the sidebar says so kindly.</summary>
    public static bool BrokenToday => Judge(DateTime.Today) == DayOutcome.Broken;

    /// <summary>An emergency unlock went through: today no longer counts.</summary>
    public static void RecordUnlock()
    {
        _ = Record; // the series that ends here stays the record, if it is one
        Data.Unlocks.Add(DateTime.Today);
        Save();
        Changed?.Invoke();
    }

    public static DayOutcome Judge(DateTime day)
    {
        day = day.Date;
        if (Data.Unlocks.Contains(day)) return DayOutcome.Broken;
        if (!ScreenTime.HasDataOn(day)) return DayOutcome.Unused;
        var target = Profile.Current.TargetHours;
        return target > 0 && ScreenTime.TotalOn(day).TotalHours > target ? DayOutcome.Broken : DayOutcome.Held;
    }

    private static Saved? Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Saved>(SharedFile.ReadAllText(FilePath));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // An unreadable file starts a new series: nothing worse.
        }
        return null;
    }

    private static void Save()
    {
        try
        {
            var data = Data;
            data.Unlocks = data.Unlocks.Select(d => d.Date).Where(d => d > DateTime.Today.AddDays(-DaysKept)).Distinct().ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            SharedFile.WriteAllText(FilePath, JsonSerializer.Serialize(data));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not saved this time: the series is only an encouragement.
        }
    }
}