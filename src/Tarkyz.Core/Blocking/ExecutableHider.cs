using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Tarkyz.Core.Blocking;

/// <summary>
/// Fallback for apps that are hard to kill reliably (e.g. they auto-relaunch, or they are
/// a shortcut/UWP wrapper rather than a plain exe). Instead of fighting the process, this
/// renames the target executable on disk for the duration of the block and puts back a
/// tiny stub that just explains it is temporarily blocked. The original is restored exactly
/// as it was when the rule ends.
///
/// This only touches files the user explicitly picked (via AllowHideExecutableFallback on
/// the rule) and keeps a manifest so restoration is always possible, even after a crash.
/// </summary>
public class ExecutableHider
{
    private readonly string _manifestPath;

    public ExecutableHider(string? rootDir = null)
    {
        var root = rootDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Tarkyz");
        Directory.CreateDirectory(root);
        _manifestPath = Path.Combine(root, "hidden_exes.json");
    }

    private class HiddenEntry
    {
        public string OriginalPath { get; set; } = string.Empty;
        public string BackupPath { get; set; } = string.Empty;
        public string RuleId { get; set; } = string.Empty;
    }

    /// <summary>Hides the executable at <paramref name="exePath"/> by moving it aside and
    /// dropping a stub in its place. No-op if already hidden.</summary>
    public void Hide(string exePath, string ruleId)
    {
        if (!File.Exists(exePath)) return;

        var manifest = LoadManifest();
        if (manifest.Any(m => string.Equals(m.OriginalPath, exePath, StringComparison.OrdinalIgnoreCase)))
            return; // already hidden

        var backupPath = exePath + $".tarkyz_backup_{Guid.NewGuid():N}";
        File.Move(exePath, backupPath);

        WriteStub(exePath);

        manifest.Add(new HiddenEntry { OriginalPath = exePath, BackupPath = backupPath, RuleId = ruleId });
        SaveManifest(manifest);
    }

    /// <summary>Restores every executable that was hidden for the given rule.</summary>
    public void RestoreAllForRule(string ruleId)
    {
        var manifest = LoadManifest();
        var toRestore = manifest.Where(m => m.RuleId == ruleId).ToList();

        foreach (var entry in toRestore)
        {
            try
            {
                if (File.Exists(entry.OriginalPath))
                    File.Delete(entry.OriginalPath); // remove our stub

                if (File.Exists(entry.BackupPath))
                    File.Move(entry.BackupPath, entry.OriginalPath);
            }
            catch
            {
                // If restoration fails here, the manifest entry is kept so the service can
                // retry on next tick rather than silently losing track of the original file.
                continue;
            }

            manifest.Remove(entry);
        }

        SaveManifest(manifest);
    }

    public void RestoreAll()
    {
        var manifest = LoadManifest();
        foreach (var ruleId in manifest.Select(m => m.RuleId).Distinct().ToList())
            RestoreAllForRule(ruleId);
    }

    private static void WriteStub(string exePath)
    {
        // A real build would compile a tiny native/.NET stub exe that shows a short
        // "this app is blocked by Tarkyz" message and exits. For this scaffold we drop a
        // placeholder marker file with the right name so the manifest/restore flow is
        // exercised end to end; swap in a real stub executable before shipping.
        File.WriteAllText(exePath, "This application is temporarily blocked by Tarkyz.");
    }

    private List<HiddenEntry> LoadManifest()
    {
        if (!File.Exists(_manifestPath)) return new List<HiddenEntry>();
        var json = File.ReadAllText(_manifestPath);
        return JsonSerializer.Deserialize<List<HiddenEntry>>(json) ?? new List<HiddenEntry>();
    }

    private void SaveManifest(List<HiddenEntry> manifest)
    {
        var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_manifestPath, json);
    }
}
