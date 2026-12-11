using System;
using System.Collections.Generic;
using System.Linq;

namespace Tarkyz.Core.Blocking;

public sealed record KnownSite(string Name, string Domain, params string[] AlsoBlock);

/// <summary>
/// Well-known distracting sites. Used by the rule editor (one-click buttons) and by the
/// blocker, so that blocking "youtube.com" also covers youtu.be and the like.
/// </summary>
public static class SiteCatalog
{
    public static IReadOnlyList<KnownSite> Popular { get; } = new KnownSite[]
    {
        new("YouTube", "youtube.com", "youtu.be", "youtube-nocookie.com",
            "music.youtube.com", "gaming.youtube.com", "tv.youtube.com", "studio.youtube.com"),
        new("Instagram", "instagram.com", "instagr.am", "i.instagram.com", "l.instagram.com"),
        new("TikTok", "tiktok.com", "vm.tiktok.com", "vt.tiktok.com"),
        new("Facebook", "facebook.com", "fb.com", "fb.me", "fb.watch",
            "mbasic.facebook.com", "free.facebook.com", "l.facebook.com", "business.facebook.com"),
        new("X / Twitter", "x.com", "twitter.com"),
        new("Snapchat", "snapchat.com", "story.snapchat.com", "accounts.snapchat.com"),
        new("Reddit", "reddit.com", "np.reddit.com", "i.reddit.com", "sh.reddit.com",
            "redd.it", "i.redd.it", "v.redd.it", "preview.redd.it"),
        new("Twitch", "twitch.tv", "clips.twitch.tv", "player.twitch.tv", "dashboard.twitch.tv"),
        new("Netflix", "netflix.com"),
        new("Prime Video", "primevideo.com"),
        new("Disney+", "disneyplus.com"),
        new("Discord", "discord.com", "discordapp.com", "discord.gg", "canary.discord.com", "ptb.discord.com"),
        new("WhatsApp", "whatsapp.com", "wa.me"),
        new("Pinterest", "pinterest.com", "pinterest.fr", "pin.it")
    };

    /// <summary>
    /// Subdomains that almost every site uses. The hosts file knows no « *.site.com », so each
    /// blocked site gets these written out; the browser extension covers every other subdomain.
    /// </summary>
    public static IReadOnlyList<string> CommonSubdomains { get; } = new[]
    {
        "www", "m", "mobile", "web", "app", "touch", "old", "new", "beta", "fr", "en"
    };

    /// <summary>The domain itself, then the other addresses of the same site.</summary>
    public static IEnumerable<string> Expand(string domain)
    {
        var site = Popular.FirstOrDefault(s => s.Domain == domain);
        return site == null ? new[] { domain } : site.AlsoBlock.Prepend(domain);
    }

    /// <summary>
    /// Every address the hosts file must send nowhere for these domains: each one, plus its
    /// common subdomains unless it already is a subdomain of another one (« music.youtube.com »
    /// needs no « www.music.youtube.com »).
    /// </summary>
    public static IEnumerable<string> HostNames(IEnumerable<string> domains)
    {
        var all = domains.Distinct().ToList();
        return all
            .SelectMany(domain => all.Any(other => IsUnder(domain, other))
                ? new[] { domain }
                : CommonSubdomains.Select(sub => $"{sub}.{domain}").Prepend(domain))
            .Distinct();
    }

    /// <summary>« old.reddit.com » is under « reddit.com »; « notreddit.com » is not.</summary>
    public static bool IsUnder(string host, string domain) =>
        host.EndsWith("." + domain, StringComparison.Ordinal);

    /// <summary>« youtube.com » or « music.youtube.com » → « YouTube ». Any other domain is its own name.</summary>
    public static string NameOf(string domain) =>
        Popular.FirstOrDefault(s => s.Domain == domain || s.AlsoBlock.Contains(domain) || IsUnder(domain, s.Domain))?.Name ?? domain;

    /// <summary>« youtube » or « prime video » → the matching domain, or null.</summary>
    public static string? FindByName(string text)
    {
        static string Simplify(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        var wanted = Simplify(text);
        if (wanted.Length == 0) return null;
        return Popular.FirstOrDefault(s => s.Name.Split('/').Append(s.Name).Any(n => Simplify(n) == wanted))?.Domain;
    }
}
