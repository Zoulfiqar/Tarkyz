using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Tarkyz.Core.Models;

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
    private readonly string _rootDir;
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
        _rootDir = rootDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Tarkyz");

        Directory.CreateDirectory(_rootDir);

        _rulesPath = Path.Combine(_rootDir, "rules.json");
        _settingsPath = Path.Combine(_rootDir, "settings.json");
        _emergencyPath = Path.Combine(_rootDir, "emergency.json");
    }

    public List<BlockRule> LoadRules()
    {
        lock (_lock)
        {
            if (!File.Exists(_rulesPath)) return new List<BlockRule>();
            var json = File.ReadAllText(_rulesPath);
            return JsonSerializer.Deserialize<List<BlockRule>>(json) ?? new List<BlockRule>();
        }
    }

    public void SaveRules(List<BlockRule> rules)
    {
        lock (_lock)
        {
            var json = JsonSerializer.Serialize(rules, JsonOptions);
            AtomicWrite(_rulesPath, json);
        }
    }

    public AppSettings LoadSettings()
    {
        lock (_lock)
        {
            if (!File.Exists(_settingsPath)) return new AppSettings();
            var json = File.ReadAllText(_settingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        lock (_lock)
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            AtomicWrite(_settingsPath, json);
        }
    }

    public List<EmergencyUnlock> LoadEmergencyHistory()
    {
        lock (_lock)
        {
            if (!File.Exists(_emergencyPath)) return new List<EmergencyUnlock>();
            var json = File.ReadAllText(_emergencyPath);
            return JsonSerializer.Deserialize<List<EmergencyUnlock>>(json) ?? new List<EmergencyUnlock>();
        }
    }

    public void SaveEmergencyHistory(List<EmergencyUnlock> history)
    {
        lock (_lock)
        {
            // Keep the file from growing forever: retain the last 90 days only.
            var trimmed = history.Where(h => h.RequestedUtc > DateTime.UtcNow.AddDays(-90)).ToList();
            var json = JsonSerializer.Serialize(trimmed, JsonOptions);
            AtomicWrite(_emergencyPath, json);
        }
    }

    private static void AtomicWrite(string path, string content)
    {
        var tmpPath = path + ".tmp";
        File.WriteAllText(tmpPath, content);
        File.Copy(tmpPath, path, overwrite: true);
        File.Delete(tmpPath);
    }
}
