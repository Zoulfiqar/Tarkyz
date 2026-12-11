using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Tarkyz.Core.Updates;

/// <summary>Published versions of Tarkyz, named after their tag: « v0.3 ».</summary>
public static class Release
{
    public const string LatestUrl = "https://github.com/Zoulfiqar/Tarkyz/releases/latest";
    private const string TagUrl = "https://github.com/Zoulfiqar/Tarkyz/releases/tag/";

    private static readonly Regex Tag = new(@"\Av(\d{1,4})\.(\d{1,4})(?:\.(\d{1,4}))?\z", RegexOptions.CultureInvariant);

    /// <summary>GitHub answers the "latest" address with the address of that version. Null when it
    /// is anything else than a version of Tarkyz.</summary>
    public static Version? FromRedirect(Uri? address)
    {
        if (address is not { IsAbsoluteUri: true }) return null;
        var text = address.AbsoluteUri;
        if (!text.StartsWith(TagUrl, StringComparison.OrdinalIgnoreCase)) return null;

        var match = Tag.Match(text[TagUrl.Length..]);
        return match.Success ? new Version(Number(1), Number(2), match.Groups[3].Success ? Number(3) : 0) : null;

        int Number(int group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>Three numbers, whatever the version has: 0.3 and 0.3.0.0 are the same one.</summary>
    public static Version Simplify(Version version) =>
        new(version.Major, version.Minor, Math.Max(0, version.Build));

    /// <summary>« 0.3 », or « 0.3.1 ».</summary>
    public static string Name(Version version) =>
        version.Build > 0 ? version.ToString(3) : version.ToString(2);

    public static string PageOf(Version version) => TagUrl + "v" + Name(version);
}
