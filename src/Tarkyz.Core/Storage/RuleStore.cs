using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Tarkyz.Core.Models;
using Tarkyz.Core.Strict;

namespace Tarkyz.Core.Storage;

/// <summary>
/// Persists rules, settings, and emergency-unlock history as JSON under ProgramData.
/// This store is only ever written to by the Service process (which runs elevated /
/// as LocalSystem). The UI never writes to disk directly - it must go through the
/// Service's IPC, which is what makes Strict Mode meaningful: a normal user account
/// cannot edit the rules file by hand to remove a lock.
/// </summary>
public class RuleStore
{
    private readonly string _rulesPath;
    private readonly string _settingsPath;
    private readonly string _emergencyPath;
    private readonly object _lock = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public RuleStore(string? rootDir = null)
    {
        var folder = rootDir ?? DefaultFolder;
        Directory.CreateDirectory(folder);

        _rulesPath = Path.Combine(folder, "rules.json");
        _settingsPath = Path.Combine(folder, "settings.json");
        _emergencyPath = Path.Combine(folder, "emergency.json");
    }

    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Tarkyz");

    public List<BlockRule> LoadRules() =>
        Load<List<BlockRule>>(_rulesPath)
            .Where(r => r != null && !string.IsNullOrEmpty(r.Id))
            .Select(RuleGuard.Clean)
            .ToList();

    public void SaveRules(List<BlockRule> rules) => Save(_rulesPath, rules);

    public AppSettings LoadSettings() => Load<AppSettings>(_settingsPath);

    public List<EmergencyUnlock> LoadEmergencyHistory() => Load<List<EmergencyUnlock>>(_emergencyPath);

    public void SaveEmergencyHistory(List<EmergencyUnlock> history)
    {
        // Keep the file from growing forever: retain the last 90 days only.
        Save(_emergencyPath, history.Where(h => h.RequestedUtc > DateTime.UtcNow.AddDays(-90)).ToList());
    }

    /// <summary>A file damaged by a power cut falls back to its previous version, rather than
    /// stopping every block.</summary>
    private T Load<T>(string path) where T : class, new()
    {
        lock (_lock)
        {
            return Read(path) ?? Read(path + ".bak") ?? new T();
        }

        static T? Read(string file)
        {
            if (!File.Exists(file)) return null;
            try
            {
                return JsonSerializer.Deserialize<T>(File.ReadAllText(file));
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    private void Save<T>(string path, T content)
    {
        lock (_lock)
        {
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(content, JsonOptions));
            // The new file takes the place of the old one in a single step.
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak", ignoreMetadataErrors: true);
            else File.Move(temporary, path);
        }
    }
}
