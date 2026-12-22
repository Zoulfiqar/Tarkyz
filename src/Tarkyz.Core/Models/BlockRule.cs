using System;
using System.Collections.Generic;

namespace Tarkyz.Core.Models;

/// <summary>
/// A single blocking rule: a set of apps and/or websites, an optional schedule,
/// and an optional Strict Mode lock.
/// </summary>
public class BlockRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "New rule";

    /// <summary>Executable file names to block, e.g. "chrome.exe", "steam.exe".</summary>
    public List<string> BlockedApps { get; set; } = new();

    /// <summary>Domains to block, e.g. "youtube.com". Subdomains are blocked automatically.</summary>
    public List<string> BlockedDomains { get; set; } = new();

    /// <summary>Those of <see cref="BlockedDomains"/> whose name is shown nowhere. They are blocked
    /// like the others: this only changes what is on the screen.</summary>
    public List<string> HiddenDomains { get; set; } = new();

    /// <summary>Also blocks adult sites: the best known ones (see AdultSites), and through the browser
    /// extension any other that its address gives away.</summary>
    public bool BlockAdult { get; set; }

    /// <summary>Exam mode: while the rule is active, every site but these is blocked (by the browser
    /// extension), and browsers without it are closed. Empty = not an exam rule.</summary>
    public List<string> AllowedDomains { get; set; } = new();

    public bool IsExam => AllowedDomains.Count > 0;

    /// <summary>If true, the rule is active right now regardless of schedule (manual "focus session").</summary>
    public bool ManuallyActive { get; set; }

    /// <summary>If set, the manual session ends automatically at this UTC time.</summary>
    public DateTime? ManualSessionEndsUtc { get; set; }

    /// <summary>When the manual session began (for its progress bar).</summary>
    public DateTime? ManualSessionStartedUtc { get; set; }

    /// <summary>Recurring schedule; null means the rule only runs when manually started.</summary>
    public Schedule? Schedule { get; set; }

    /// <summary>Minutes a day the rule's apps may be used, all together; past that the rule is
    /// active until midnight. Null = no limit.</summary>
    public int? DailyLimitMinutes { get; set; }

    /// <summary>Seconds used on <see cref="UsedDay"/>. Only the service writes these two.</summary>
    public double UsedSeconds { get; set; }

    /// <summary>Local day (yyyy-MM-dd) that UsedSeconds is about.</summary>
    public string? UsedDay { get; set; }

    public static string TodayKey() =>
        Strict.Clock.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public TimeSpan UsedToday() => TimeSpan.FromSeconds(UsedDay == TodayKey() ? UsedSeconds : 0);

    public bool LimitReached() => DailyLimitMinutes is { } limit && UsedToday().TotalMinutes >= limit;

    /// <summary>Whether the rule is enabled at all (master on/off switch).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>After an emergency unlock: when the service turns the rule back on by itself.
    /// Only the service writes it.</summary>
    public DateTime? ResumeUtc { get; set; }

    /// <summary>Strict Mode: while the rule is active, it cannot be disabled/deleted/edited
    /// without going through the Emergency flow.</summary>
    public bool StrictMode { get; set; }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}
