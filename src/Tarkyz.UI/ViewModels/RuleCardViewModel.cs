using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Tarkyz.Core.Blocking;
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

    /// <summary>Apps (▲, file name only) then sites (◆). All the discreet ones share a single « ◆ ••• ».</summary>
    public IReadOnlyList<string> Tags => Rule.BlockedApps
        .Select(a => "▲ " + Path.GetFileName(a))
        .Concat(Rule.BlockedDomains.Where(d => !BlockedSite.IsHidden(Rule, d)).Select(d => "◆ " + d))
        .Concat(Rule.BlockAdult || Rule.BlockedDomains.Any(d => BlockedSite.IsHidden(Rule, d))
            ? new[] { "◆ " + BlockedSite.HiddenName } : Array.Empty<string>())
        .Concat(Rule.AllowedDomains.Select(d => Lang.T("◇ seulement ") + d))
        .ToList();

    public bool HasTags => Rule.BlockedApps.Count + Rule.BlockedDomains.Count + Rule.AllowedDomains.Count > 0 || Rule.BlockAdult;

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
        "inactive" => HasLimit ? Lang.T("(◔) limite") : "( ) inactive",
        _ => Lang.T("(-) désactivée")
    };

    public string ScheduleText
    {
        get
        {
            if (Rule.Schedule is not { Days.Count: > 0 } s) return Lang.T(HasLimit ? "◔ limite par jour" : "pas de planning");
            if (s.IsAlways) return Lang.T("◷ toujours active");
            if (s.IsWholeDay) return $"◷ {DaysText(s.Days)} · " + Lang.T("toute la journée");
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
                ? AsciiFx.ProgressBar(1, 16) + Lang.Pick($" limite de {limit} min atteinte · retour à minuit", $" {limit} min limit reached · back at midnight")
                : AsciiFx.ProgressBar(used / limit, 16) + Lang.Pick($" {(int)used} min sur {limit} aujourd'hui", $" {(int)used} of {limit} min today");
        }
    }

    public string RemainingText
    {
        get
        {
            if (!Rule.Enabled && Rule.ResumeUtc is { } resume)
            {
                // After an emergency: 24 hours later at most, so today or tomorrow.
                var at = resume.ToLocalTime();
                return at.Date > DateTime.Today
                    ? Lang.Pick($"se réactive demain à {at:HH:mm}", $"back on tomorrow at {at:HH:mm}")
                    : Lang.Pick($"se réactive à {at:HH:mm}", $"back on at {at:HH:mm}");
            }
            if (!IsActiveNow || RuleEngine.ActiveUntil(Rule) is not { } end) return string.Empty;
            var left = end - DateTime.Now;
            if (left <= TimeSpan.Zero) return string.Empty;
            return left.TotalMinutes < 60
                ? Lang.Pick($"fin dans {Math.Ceiling(left.TotalMinutes)} min", $"ends in {Math.Ceiling(left.TotalMinutes)} min")
                : Lang.Pick($"fin dans {(int)left.TotalHours} h {left.Minutes:00}", $"ends in {(int)left.TotalHours} h {left.Minutes:00}");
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
            return AsciiFx.ProgressBar(FocusProgress, 16) + Lang.Pick($" session focus · {Math.Ceiling(left.TotalMinutes)} min", $" focus session · {Math.Ceiling(left.TotalMinutes)} min");
        }
    }

    // Which actions the card offers. A locked rule can still gain apps/sites (« renforcer »),
    // but deleting it or ending it early only goes through the emergency flow.
    public bool CanStartSession => Rule.Enabled && !IsActiveNow;
    public bool CanEnable => !Rule.Enabled;
    public bool CanDelete => !IsLocked;
    public bool CanRequestEmergency => IsLocked;
    public string EditLabel => Lang.T(IsLocked ? "> renforcer" : "> modifier");

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(BlockRule rule)
    {
        Rule = rule;
        Refresh();
    }

    /// <summary>Re-evaluates every computed property (time-based states change on their own).</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    private static string DaysText(List<DayOfWeek> days)
    {
        var set = days.ToHashSet();
        if (set.Count == 7) return Lang.T("tous les jours");
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        if (set.Count == 5 && weekdays.All(set.Contains)) return Lang.T("lun-ven");
        if (set.Count == 2 && set.Contains(DayOfWeek.Saturday) && set.Contains(DayOfWeek.Sunday)) return Lang.T("week-end");

        var order = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };
        var names = new Dictionary<DayOfWeek, string>
        {
            [DayOfWeek.Monday] = "lun", [DayOfWeek.Tuesday] = "mar", [DayOfWeek.Wednesday] = "mer",
            [DayOfWeek.Thursday] = "jeu", [DayOfWeek.Friday] = "ven", [DayOfWeek.Saturday] = "sam", [DayOfWeek.Sunday] = "dim"
        };
        return string.Join(" ", order.Where(set.Contains).Select(d => Lang.T(names[d])));
    }
}
