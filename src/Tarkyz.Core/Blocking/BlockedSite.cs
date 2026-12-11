using System;
using System.Collections.Generic;
using System.Linq;
using Tarkyz.Core.Models;
using Tarkyz.Core.Strict;

namespace Tarkyz.Core.Blocking;

/// <summary>A site blocked right now, as the browser extension's page explains it.</summary>
public class BlockedSite
{
    /// <summary>« youtu.be ». Its www. and m. addresses are blocked as well.</summary>
    public string Domain { get; set; } = string.Empty;

    /// <summary>« YouTube », or the domain when it is not a well-known site.</summary>
    public string Name { get; set; } = string.Empty;

    public string Rule { get; set; } = string.Empty;

    public bool Strict { get; set; }

    /// <summary>Null when the block has no known end.</summary>
    public DateTime? UntilUtc { get; set; }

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
                    UntilUtc = RuleEngine.ActiveUntil(rule)?.ToUniversalTime()
                })))
        .GroupBy(site => site.Domain)
        .Select(same => same.OrderByDescending(site => site.UntilUtc ?? DateTime.MaxValue).First())
        .ToList();
}
