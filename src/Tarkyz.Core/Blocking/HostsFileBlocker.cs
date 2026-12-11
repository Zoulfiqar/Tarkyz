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

    /// <summary>Gives every byte of the user's own lines back unchanged, whatever their encoding.</summary>
    private static readonly System.Text.Encoding FileEncoding = System.Text.Encoding.Latin1;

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
            .Select(DomainName.Clean) // checked here too, as it is written in a system file
            .OfType<string>()
            .SelectMany(SiteCatalog.Expand)
            .Where(d => !DomainName.IsProtected(d))
            .Distinct()
            .ToList();

        var existingLines = File.Exists(_hostsPath)
            ? File.ReadAllLines(_hostsPath, FileEncoding).ToList()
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

        var existingLines = File.ReadAllLines(_hostsPath, FileEncoding).ToList();
        var withoutManagedBlock = RemoveManagedBlock(existingLines);
        if (existingLines.SequenceEqual(withoutManagedBlock)) return;
        WriteHostsFileAtomically(withoutManagedBlock);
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

            // Inside, only lines Tarkyz could have written are dropped: should the end marker be
            // missing, the user's own lines after it are kept.
            var start = line.TrimStart();
            var ours = insideBlock && (start.StartsWith("127.0.0.1\t", StringComparison.Ordinal) || start.StartsWith("::1\t", StringComparison.Ordinal));
            if (!ours)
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
        File.WriteAllLines(tmpPath, lines, FileEncoding);

        if (File.Exists(_hostsPath))
        {
            var attributes = File.GetAttributes(_hostsPath);
            if (attributes.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(_hostsPath, attributes & ~FileAttributes.ReadOnly);
        }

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
                FileName = Path.Combine(Environment.SystemDirectory, "ipconfig.exe"),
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
