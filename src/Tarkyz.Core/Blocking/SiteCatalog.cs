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
        new("YouTube", "youtube.com", "youtu.be", "youtube-nocookie.com", "music.youtube.com"),
        new("Instagram", "instagram.com"),
        new("TikTok", "tiktok.com", "vm.tiktok.com"),
        new("Facebook", "facebook.com", "fb.com", "web.facebook.com"),
        new("X / Twitter", "x.com", "twitter.com", "mobile.twitter.com"),
        new("Snapchat", "snapchat.com", "web.snapchat.com"),
        new("Reddit", "reddit.com", "old.reddit.com", "new.reddit.com"),
        new("Twitch", "twitch.tv"),
        new("Netflix", "netflix.com"),
        new("Prime Video", "primevideo.com"),
        new("Disney+", "disneyplus.com"),
        new("Discord", "discord.com", "discordapp.com"),
        new("WhatsApp", "whatsapp.com", "web.whatsapp.com"),
        new("Pinterest", "pinterest.com", "pinterest.fr", "fr.pinterest.com")
    };

    /// <summary>The domain itself, then the other addresses of the same site.</summary>
    public static IEnumerable<string> Expand(string domain)
    {
        var site = Popular.FirstOrDefault(s => s.Domain == domain);
        return site == null ? new[] { domain } : site.AlsoBlock.Prepend(domain);
    }

    /// <summary>« youtube.com » → « YouTube ». Any other domain is its own name.</summary>
    public static string NameOf(string domain) =>
        Popular.FirstOrDefault(s => s.Domain == domain || s.AlsoBlock.Contains(domain))?.Name ?? domain;

    /// <summary>« youtube » or « prime video » → the matching domain, or null.</summary>
    public static string? FindByName(string text)
    {
        static string Simplify(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        var wanted = Simplify(text);
        if (wanted.Length == 0) return null;
        return Popular.FirstOrDefault(s => s.Name.Split('/').Append(s.Name).Any(n => Simplify(n) == wanted))?.Domain;
    }
}
