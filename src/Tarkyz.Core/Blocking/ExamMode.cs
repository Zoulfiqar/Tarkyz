using System;
using System.Collections.Generic;
using System.Linq;
using Tarkyz.Core.Models;
using Tarkyz.Core.Strict;

namespace Tarkyz.Core.Blocking;

/// <summary>
/// Exam mode in progress: every site but a few is blocked. The hosts file can only block sites it
/// is given, so this is done by the browser extension; browsers without it are closed instead.
/// </summary>
public class ExamMode
{
    /// <summary>Browsers Tarkyz knows. One of them stays open only while its extension speaks to Tarkyz.</summary>
    public static IReadOnlyCollection<string> Browsers { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "msedge.exe", "chrome.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe", "chromium.exe",
        "iexplore.exe", "librewolf.exe", "waterfox.exe", "floorp.exe", "zen.exe", "thorium.exe", "arc.exe"
    };

    public string Rule { get; set; } = string.Empty;
    public bool Strict { get; set; }
    public DateTime? UntilUtc { get; set; }

    /// <summary>The sites that stay open, with their other addresses (youtube.com, youtu.be…).</summary>
    public List<string> Allowed { get; set; } = new();

    /// <summary>Null when no exam rule is active. With several, only the sites they all allow stay open.</summary>
    public static ExamMode? From(IEnumerable<BlockRule> rules)
    {
        var exams = rules.Where(rule => rule.IsExam && RuleEngine.IsActiveNow(rule)).ToList();
        if (exams.Count == 0) return null;

        var allowed = exams
            .Select(rule => rule.AllowedDomains.Select(DomainName.CleanAllowed).OfType<string>()
                .SelectMany(SiteCatalog.Expand).ToHashSet(StringComparer.OrdinalIgnoreCase))
            .Aggregate((all, next) => { all.IntersectWith(next); return all; });
        var longest = exams.OrderByDescending(rule => RuleEngine.ActiveUntil(rule) ?? DateTime.MaxValue).First();
        return new ExamMode
        {
            Rule = longest.Name,
            Strict = exams.Any(rule => rule.StrictMode),
            UntilUtc = RuleEngine.ActiveUntil(longest)?.ToUniversalTime(),
            Allowed = allowed.OrderBy(domain => domain, StringComparer.Ordinal).ToList()
        };
    }

    /// <summary>
    /// The browsers to close now: open for a while, and not heard from through the extension lately.
    /// </summary>
    /// <param name="openSince">Browsers open, and since when (steady milliseconds).</param>
    /// <param name="lastHeard">When each browser's extension last spoke to Tarkyz.</param>
    public static List<string> BrowsersToClose(IReadOnlyDictionary<string, long> openSince,
        IReadOnlyDictionary<string, long> lastHeard, long now, long patienceMs = 15_000) =>
        openSince
            .Where(open => Browsers.Contains(open.Key) && now - open.Value >= patienceMs)
            .Where(open => !lastHeard.TryGetValue(open.Key, out var heard) || now - heard >= patienceMs)
            .Select(open => open.Key)
            .ToList();
}