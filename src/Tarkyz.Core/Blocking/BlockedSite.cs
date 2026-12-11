using System;
using System.Collections.Generic;
using System.Linq;
using Tarkyz.Core.Models;
using Tarkyz.Core.Strict;

namespace Tarkyz.Core.Blocking;

/// <summary>A site blocked right now, as the browser extension's page explains it.</summary>
public class BlockedSite
{
    /// <summary>« youtu.be ». All its subdomains are blocked as well.</summary>
    public string Domain { get; set; } = string.Empty;

    /// <summary>« YouTube », or the domain when it is not a well-known site.</summary>
    public string Name { get; set; } = string.Empty;

    public string Rule { get; set; } = string.Empty;

    public bool Strict { get; set; }

    /// <summary>Null when the block has no known end.</summary>
    public DateTime? UntilUtc { get; set; }

    /// <summary>The daily limit in minutes, when it is what blocks the site.</summary>
    public int? LimitMinutes { get; set; }

    /// <summary>When several rules block a site, the one that holds it the longest is named.</summary>
    public static List<BlockedSite> From(IEnumerable<BlockRule> rules) => rules
        .Where(RuleEngine.IsActiveNow)
        .SelectMany(rule => rule.BlockedDomains
            .Select(DomainName.Clean)
            .OfType<string>()
            .SelectMany(domain => SiteCatalog.Expand(domain)
                .Where(d => !DomainName.IsProtected(d))
                .Select(d => new BlockedSite
                {
                    Domain = d,
                    Name = SiteCatalog.NameOf(domain),
                    Rule = rule.Name,
                    Strict = rule.StrictMode,
                    UntilUtc = RuleEngine.ActiveUntil(rule)?.ToUniversalTime(),
                    LimitMinutes = rule.LimitReached() ? rule.DailyLimitMinutes : null
                })))
        .GroupBy(site => site.Domain)
        .Select(same => same.OrderByDescending(site => site.UntilUtc ?? DateTime.MaxValue).First())
        .ToList();
}

/// <summary>A site still open, but with a daily limit: the browser extension counts the time spent on it.</summary>
public class LimitedSite
{
    public string Domain { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Rule { get; set; } = string.Empty;
    public int LimitMinutes { get; set; }
    public double UsedSeconds { get; set; }

    /// <summary>When several rules limit a site, the one closest to its limit is named.</summary>
    public static List<LimitedSite> From(IEnumerable<BlockRule> rules) => rules
        .Where(rule => rule is { Enabled: true, DailyLimitMinutes: not null } && !RuleEngine.IsActiveNow(rule))
        .SelectMany(rule => DomainsOf(rule).Select(domain => new LimitedSite
        {
            Domain = domain,
            Name = SiteCatalog.NameOf(domain),
            Rule = rule.Name,
            LimitMinutes = rule.DailyLimitMinutes!.Value,
            UsedSeconds = Math.Round(rule.UsedToday().TotalSeconds)
        }))
        .GroupBy(site => site.Domain)
        .Select(same => same.OrderBy(site => site.LimitMinutes * 60 - site.UsedSeconds).First())
        .ToList();

    /// <summary>The domains a rule blocks, aliases included, never a protected one.</summary>
    internal static IEnumerable<string> DomainsOf(BlockRule rule) => rule.BlockedDomains
        .Select(DomainName.Clean)
        .OfType<string>()
        .SelectMany(SiteCatalog.Expand)
        .Where(d => !DomainName.IsProtected(d))
        .Distinct(StringComparer.OrdinalIgnoreCase);
}
