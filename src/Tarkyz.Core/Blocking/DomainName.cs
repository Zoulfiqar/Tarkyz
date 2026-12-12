using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Tarkyz.Core.Blocking;

/// <summary>Website addresses, as people type them and as the hosts file wants them.</summary>
public static class DomainName
{
    private static readonly Regex Valid = new(
        @"\A(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z](?:[a-z0-9-]{0,61}[a-z0-9])\z",
        RegexOptions.CultureInvariant);

    /// <summary>Blocking these could leave the PC without updates or protection, so a malicious
    /// program must not be able to use Tarkyz for it.</summary>
    private static readonly string[] Protected =
    {
        "microsoft.com", "windowsupdate.com", "windows.com", "live.com", "msftconnecttest.com",
        "office.com", "azure.com", "azureedge.net", "microsoftonline.com", "digicert.com",
        "kaspersky.com", "avast.com", "avg.com", "avira.com", "bitdefender.com", "eset.com", "f-secure.com",
        "malwarebytes.com", "mcafee.com", "norton.com", "sophos.com", "trendmicro.com", "virustotal.com"
    };

    public static bool IsProtected(string domain) =>
        Protected.Any(p => domain == p || domain.EndsWith("." + p, StringComparison.Ordinal));

    /// <summary>« https://www.YouTube.com/watch » → « youtube.com ». Null when it is not a usable
    /// address: this text ends up in a system file, so anything doubtful is refused.</summary>
    public static string? Clean(string? raw) =>
        Strip(raw) is { } value && Valid.IsMatch(value) && !IsProtected(value) ? value : null;

    private static readonly Regex IPv4 = new(@"\A(?:(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\.){3}(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\z",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// For an allowlist, which never reaches the hosts file: Microsoft sites (Teams, Forms, sign-in)
    /// may be allowed, and so may localhost and an intranet IPv4 address.
    /// </summary>
    public static string? CleanAllowed(string? raw) =>
        Strip(raw) is { } value && (Valid.IsMatch(value) || value == "localhost" || IPv4.IsMatch(value)) ? value : null;

    private static string? Strip(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 2000) return null;

        var value = raw.Trim().ToLowerInvariant();
        var scheme = value.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) value = value[(scheme + 3)..];
        var cut = value.IndexOfAny(new[] { '/', '?', '#', ':' });
        if (cut >= 0) value = value[..cut];
        if (value.StartsWith("www.", StringComparison.Ordinal)) value = value[4..];
        value = value.Trim('.');

        try
        {
            value = new IdnMapping().GetAscii(value); // « café.fr » → « xn--caf-dma.fr »
        }
        catch (ArgumentException)
        {
            return null;
        }
        return value.Length is > 0 and <= 253 ? value : null;
    }
}
