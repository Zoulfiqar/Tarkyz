using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Models;

namespace Tarkyz.Core.Strict;

/// <summary>
/// Rules come from outside the service (the app, a file), and the service has every right on
/// the PC: nothing is used before it has been through here.
/// </summary>
public static class RuleGuard
{
    public const int MaxRules = 100;
    private const int MaxEntries = 300;

    /// <summary>Fixes the rule in place, and returns it.</summary>
    public static BlockRule Clean(BlockRule rule)
    {
        rule.Id ??= string.Empty;

        var name = new string((rule.Name ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        rule.Name = name.Length == 0 ? "Règle" : name.Length > 80 ? name[..80] : name;

        rule.BlockedApps = CleanList(rule.BlockedApps, CleanApp);
        rule.BlockedDomains = CleanList(rule.BlockedDomains, DomainName.Clean);
        rule.HiddenDomains = CleanList(rule.HiddenDomains, DomainName.Clean)
            .Where(d => rule.BlockedDomains.Contains(d, StringComparer.OrdinalIgnoreCase)).ToList();
        rule.AllowedDomains = CleanList(rule.AllowedDomains, DomainName.CleanAllowed);

        if (rule.DailyLimitMinutes is < 1 or > 1439) rule.DailyLimitMinutes = null;
        if (rule.UsedSeconds is < 0 or > 86_400) rule.UsedSeconds = 0;

        if (rule.Schedule is { } s)
        {
            s.Days = (s.Days ?? new List<DayOfWeek>()).Where(d => Enum.IsDefined(d)).Distinct().ToList();
            var day = TimeSpan.FromDays(1);
            if (s.Days.Count == 0 || s.StartTime < TimeSpan.Zero || s.StartTime >= day
                || s.EndTime < TimeSpan.Zero || s.EndTime >= day)
                rule.Schedule = null;
        }
        return rule;
    }

    /// <summary>Just the .exe name; null when it is not one, or when Windows needs it.</summary>
    public static string? CleanApp(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var name = raw.Trim().Trim('"');
        var cut = name.LastIndexOfAny(new[] { '\\', '/' });
        if (cut >= 0) name = name[(cut + 1)..];
        if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";
        if (name.Length is <= 4 or > 120 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        return ProcessWatcher.IsProtected(name) ? null : name;
    }

    private static List<string> CleanList(List<string>? raw, Func<string?, string?> clean) =>
        (raw ?? new List<string>())
            .Select(clean)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxEntries)
            .ToList();
}
