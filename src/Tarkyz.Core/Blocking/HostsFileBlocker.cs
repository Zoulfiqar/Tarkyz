using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Tarkyz.Core.Blocking;

/// <summary>
/// Blocks domains system-wide (all browsers) by redirecting them to 127.0.0.1 in the
/// Windows hosts file. Must run with administrator/SYSTEM rights, which is why this
/// logic lives in the Service, never in the UI process.
/// </summary>
public class HostsFileBlocker
{
    private const string BeginMarker = "# >>> Tarkyz managed block (do not edit by hand) >>>";
    private const string EndMarker = "# <<< Tarkyz managed block <<<";

    private readonly string _hostsPath;

    public HostsFileBlocker(string? hostsPath = null)
    {
        _hostsPath = hostsPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "drivers", "etc", "hosts");
    }

    /// <summary>
    /// Rewrites Tarkyz's managed block in the hosts file to contain exactly the given domains.
    /// Anything outside the markers (the user's own entries) is preserved untouched.
    /// Idempotent and safe to call repeatedly (e.g. every few seconds) to self-heal if the
    /// file is edited manually while a strict rule is active.
    /// </summary>
    public void ApplyBlockedDomains(IEnumerable<string> domains)
    {
        var distinctDomains = domains
            .Select(NormalizeDomain)
            .Where(d => d.Length > 0)
            .SelectMany(SiteCatalog.Expand)
            .Where(d => !IsProtectedDomain(d))
            .Distinct()
            .ToList();

        var existingLines = File.Exists(_hostsPath)
            ? File.ReadAllLines(_hostsPath).ToList()
            : new List<string>();

        var withoutManagedBlock = RemoveManagedBlock(existingLines);

        var newBlock = BuildManagedBlock(distinctDomains);

        var combined = withoutManagedBlock.Concat(newBlock).ToList();

        // Only touch the file when something actually changed. Rewriting the hosts file
        // in a loop is both wasteful and the kind of behaviour antivirus heuristics notice.
        if (existingLines.SequenceEqual(combined)) return;

        WriteHostsFileAtomically(combined);
    }

    /// <summary>Removes Tarkyz's managed block entirely, leaving the rest of the hosts file intact.</summary>
    public void ClearAll()
    {
        if (!File.Exists(_hostsPath)) return;

        var existingLines = File.ReadAllLines(_hostsPath).ToList();
        var withoutManagedBlock = RemoveManagedBlock(existingLines);
        if (existingLines.SequenceEqual(withoutManagedBlock)) return;
        WriteHostsFileAtomically(withoutManagedBlock);
    }

    /// <summary>Never redirect Microsoft/Windows Update domains: it could break updates and
    /// Defender, and it's precisely the pattern Defender flags as hosts-file hijacking.</summary>
    private static readonly string[] ProtectedSuffixes =
    {
        "microsoft.com", "windowsupdate.com", "windows.com", "live.com",
        "msftconnecttest.com", "office.com", "azure.com"
    };

    public static bool IsProtectedDomain(string domain) =>
        ProtectedSuffixes.Any(s => domain == s || domain.EndsWith("." + s));

    /// <summary>Accepts what users naturally type ("https://www.youtube.com/watch") and
    /// reduces it to the bare domain ("youtube.com").</summary>
    private static string NormalizeDomain(string input)
    {
        var d = input.Trim().ToLowerInvariant();
        var schemeIndex = d.IndexOf("://", StringComparison.Ordinal);
        if (schemeIndex >= 0) d = d[(schemeIndex + 3)..];
        var slashIndex = d.IndexOf('/');
        if (slashIndex >= 0) d = d[..slashIndex];
        if (d.StartsWith("www.")) d = d[4..];
        return d;
    }

    private static List<string> RemoveManagedBlock(List<string> lines)
    {
        var result = new List<string>();
        var insideBlock = false;

        foreach (var line in lines)
        {
            if (line.Trim() == BeginMarker)
            {
                insideBlock = true;
                continue;
            }

            if (line.Trim() == EndMarker)
            {
                insideBlock = false;
                continue;
            }

            if (!insideBlock)
                result.Add(line);
        }

        // Trim trailing blank lines so we don't accumulate empty space on every rewrite.
        while (result.Count > 0 && string.IsNullOrWhiteSpace(result[^1]))
            result.RemoveAt(result.Count - 1);

        return result;
    }

    private static List<string> BuildManagedBlock(List<string> domains)
    {
        if (domains.Count == 0) return new List<string>();

        var block = new List<string> { string.Empty, BeginMarker };

        foreach (var domain in domains)
        {
            block.Add($"127.0.0.1\t{domain}");
            block.Add($"127.0.0.1\twww.{domain}");
            block.Add($"127.0.0.1\tm.{domain}");
            block.Add($"::1\t{domain}");
            block.Add($"::1\twww.{domain}");
            block.Add($"::1\tm.{domain}");
        }

        block.Add(EndMarker);
        return block;
    }

    private void WriteHostsFileAtomically(List<string> lines)
    {
        var tmpPath = _hostsPath + ".tarkyz_tmp";
        File.WriteAllLines(tmpPath, lines);

        // File.Replace keeps a backup and is as close to atomic as Windows allows for this file.
        if (File.Exists(_hostsPath))
            File.Replace(tmpPath, _hostsPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
        else
            File.Move(tmpPath, _hostsPath);

        FlushDnsCache();
    }

    /// <summary>Windows caches DNS answers, so without a flush an already-visited site can
    /// keep loading for a few minutes after being blocked (or stay blocked after release).</summary>
    private static void FlushDnsCache()
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "ipconfig",
                Arguments = "/flushdns",
                CreateNoWindow = true,
                UseShellExecute = false
            });
            p?.WaitForExit(5000);
        }
        catch
        {
            // Non-fatal: the block still applies once the cache entry expires.
        }
    }
}
