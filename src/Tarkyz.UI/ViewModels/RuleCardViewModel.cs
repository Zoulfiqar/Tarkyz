using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Tarkyz.Core.Models;
using Tarkyz.Core.Strict;
using Tarkyz.UI.Controls;

namespace Tarkyz.UI.ViewModels;

/// <summary>Display wrapper around a BlockRule for one card of the rules list.</summary>
public class RuleCardViewModel : INotifyPropertyChanged
{
    public RuleCardViewModel(BlockRule rule)
    {
        Rule = rule;
    }

    public BlockRule Rule { get; private set; }

    public string Name => Rule.Name;

    /// <summary>Apps (▲, file name only) then sites (◆).</summary>
    public IReadOnlyList<string> Tags => Rule.BlockedApps
        .Select(a => "▲ " + Path.GetFileName(a))
        .Concat(Rule.BlockedDomains.Select(d => "◆ " + d))
        .ToList();

    public bool HasTags => Rule.BlockedApps.Count + Rule.BlockedDomains.Count > 0;

    public bool IsActiveNow => RuleEngine.IsActiveNow(Rule);

    public bool IsLocked => RuleEngine.IsLocked(Rule);

    /// <summary>strict | active | inactive | disabled, used by the card's triggers.</summary>
    public string StatusKind => IsLocked ? "strict"
        : IsActiveNow ? "active"
        : Rule.Enabled ? "inactive" // a limit still counting looks the same, with its own label
        : "disabled";

    /// <summary>Status label; an active rule "breathes" between two frames (see AsciiFx.Frames).</summary>
    public string StatusFrames => StatusKind switch
    {
        "strict" => "[■] strict",
        "active" => "(●) active§(◉) active",
        "inactive" => HasLimit ? "(◔) limite" : "( ) inactive",
        _ => "(-) désactivée"
    };

    public string ScheduleText
    {
        get
        {
            if (Rule.Schedule is not { Days.Count: > 0 } s) return HasLimit ? "◔ limite par jour" : "pas de planning";
            return $"◷ {DaysText(s.Days)} · {s.StartTime:hh\\:mm}-{s.EndTime:hh\\:mm}";
        }
    }

    public bool HasLimit => Rule is { Enabled: true, DailyLimitMinutes: not null };

    public string LimitBarText
    {
        get
        {
            if (!HasLimit) return string.Empty;
            var limit = Rule.DailyLimitMinutes!.Value;
            var used = Rule.UsedToday().TotalMinutes;
            return used >= limit
                ? $"{AsciiFx.ProgressBar(1, 16)} limite de {limit} min atteinte · retour à minuit"
                : $"{AsciiFx.ProgressBar(used / limit, 16)} {(int)used} min sur {limit} aujourd'hui";
        }
    }

    public string RemainingText
    {
        get
        {
            if (!IsActiveNow || ActiveUntilLocal() is not { } end) return string.Empty;
            var left = end - DateTime.Now;
            if (left <= TimeSpan.Zero) return string.Empty;
            return left.TotalMinutes < 60
                ? $"fin dans {Math.Ceiling(left.TotalMinutes)} min"
                : $"fin dans {(int)left.TotalHours} h {left.Minutes:00}";
        }
    }

    /// <summary>A running focus session shows an ASCII progress bar in sun.</summary>
    public bool InFocusSession => RuleEngine.IsInManualSession(Rule) && Rule.ManualSessionEndsUtc != null;

    /// <summary>0..1, how far the focus session is.</summary>
    public double FocusProgress
    {
        get
        {
            if (Rule.ManualSessionEndsUtc is not { } end) return 0;
            // Sessions saved by an older version have no start time; they lasted an hour.
            var start = Rule.ManualSessionStartedUtc ?? end.AddHours(-1);
            return Math.Clamp((DateTime.UtcNow - start) / (end - start), 0, 1);
        }
    }

    public string FocusBarText
    {
        get
        {
            if (!InFocusSession) return string.Empty;
            var left = Rule.ManualSessionEndsUtc!.Value - DateTime.UtcNow;
            return $"{AsciiFx.ProgressBar(FocusProgress, 16)} session focus · {Math.Ceiling(left.TotalMinutes)} min";
        }
    }

    // Which actions the card offers. A locked rule can still gain apps/sites (« renforcer »),
    // but deleting it or ending it early only goes through the emergency flow.
    public bool CanStartSession => Rule.Enabled && !IsActiveNow;
    public bool CanDelete => !IsLocked;
    public bool CanRequestEmergency => IsLocked;
    public string EditLabel => IsLocked ? "> renforcer" : "> modifier";

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(BlockRule rule)
    {
        Rule = rule;
        Refresh();
    }

    /// <summary>Re-evaluates every computed property (time-based states change on their own).</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    /// <summary>When the block in progress ends (null: no known end).</summary>
    public DateTime? ActiveUntilLocal()
    {
        var sessionEnd = RuleEngine.IsInManualSession(Rule) ? Rule.ManualSessionEndsUtc?.ToLocalTime() : null;
        if (RuleEngine.IsInManualSession(Rule) && sessionEnd == null) return null; // open-ended session

        var now = DateTime.Now;
        var scheduleEnd = Rule.Schedule is { } s && s.IsActiveAt(now) ? ScheduleEnd(s, now) : (DateTime?)null;

        var limitEnd = Rule.LimitReached() ? now.Date.AddDays(1) : (DateTime?)null;

        // They can overlap: the rule stays active until the latest (null when there is none).
        return new[] { sessionEnd, scheduleEnd, limitEnd }.Max();
    }

    private static DateTime ScheduleEnd(Schedule s, DateTime now)
    {
        var todayEnd = now.Date + s.EndTime;
        if (s.StartTime <= s.EndTime) return todayEnd;
        // Overnight window: before midnight it ends tomorrow morning, after midnight today.
        return now.TimeOfDay >= s.StartTime ? todayEnd.AddDays(1) : todayEnd;
    }

    private static string DaysText(List<DayOfWeek> days)
    {
        var set = days.ToHashSet();
        if (set.Count == 7) return "tous les jours";
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        if (set.Count == 5 && weekdays.All(set.Contains)) return "lun-ven";
        if (set.Count == 2 && set.Contains(DayOfWeek.Saturday) && set.Contains(DayOfWeek.Sunday)) return "week-end";

        var order = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };
        var names = new Dictionary<DayOfWeek, string>
        {
            [DayOfWeek.Monday] = "lun", [DayOfWeek.Tuesday] = "mar", [DayOfWeek.Wednesday] = "mer",
            [DayOfWeek.Thursday] = "jeu", [DayOfWeek.Friday] = "ven", [DayOfWeek.Saturday] = "sam", [DayOfWeek.Sunday] = "dim"
        };
        return string.Join(" ", order.Where(set.Contains).Select(d => names[d]));
    }
}
