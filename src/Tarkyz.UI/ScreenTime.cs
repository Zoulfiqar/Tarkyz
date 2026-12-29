using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;
using Tarkyz.Core.Ipc;

namespace Tarkyz.UI;

/// <summary>
/// Counts how long each app is used, by looking every few seconds at which window is in
/// front. Nothing is counted when the PC is locked or untouched for five minutes. Only app
/// names and durations are kept (no window titles, no sites), for 30 days, in
/// %LocalAppData%\Tarkyz\screen-time.json: they never leave this PC.
/// </summary>
public static class ScreenTime
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(5);
    private const int DaysKept = 30;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "screen-time.json");

    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "LockApp", "LogonUI", "Idle", "ScreenSaver"
    };

    /// <summary>Day (yyyy-MM-dd) → app → seconds.</summary>
    private static Dictionary<string, Dictionary<string, double>> _days = new();
    private static readonly Dictionary<string, string> DisplayNames = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> OriginalNames = new(StringComparer.OrdinalIgnoreCase);
    private static DispatcherTimer? _timer;
    private static long _lastTick;
    private static long _lastSave;

    public static event Action? MinutePassed;

    /// <summary>Apps with a daily limit (.exe names): time spent in them is also told to the service.</summary>
    public static HashSet<string> LimitedExes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static void Start()
    {
        if (_timer != null) return;
        _days = Load() ?? new();
        _lastTick = _lastSave = Environment.TickCount64;
        _timer = new DispatcherTimer { Interval = Interval };
        _timer.Tick += (_, _) => Sample();
        _timer.Start();
    }

    /// <summary>For the browser bridge, which counts nothing itself: what the app last saved.</summary>
    public static void Reload()
    {
        if (_timer == null && Load() is { } days) _days = days;
    }

    public static TimeSpan TotalOn(DateTime day) =>
        TimeSpan.FromSeconds(_days.TryGetValue(Key(day), out var apps) ? apps.Values.Sum() : 0);

    /// <summary>Time spent in these apps on that day.</summary>
    public static TimeSpan TimeOn(DateTime day, IEnumerable<string> apps) =>
        TimeSpan.FromSeconds(_days.TryGetValue(Key(day), out var all)
            ? apps.Distinct(StringComparer.OrdinalIgnoreCase).Sum(app => all.GetValueOrDefault(app))
            : 0);
    public static bool HasDataOn(DateTime day) => _days.ContainsKey(Key(day));

    public static List<(string App, TimeSpan Time)> TopApps(DateTime day, int count) =>
        _days.TryGetValue(Key(day), out var apps)
            ? apps.OrderByDescending(a => a.Value).Take(count).Select(a => (a.Key, TimeSpan.FromSeconds(a.Value))).ToList()
            : new List<(string, TimeSpan)>();

    /// <summary>The same over several days.</summary>
    public static List<(string App, TimeSpan Time)> TopApps(IEnumerable<DateTime> days, int count) =>
        days.Where(HasDataOn)
            .SelectMany(d => _days[Key(d)])
            .GroupBy(a => a.Key)
            .Select(g => (App: g.Key, Time: TimeSpan.FromSeconds(g.Sum(a => a.Value))))
            .OrderByDescending(a => a.Time)
            .Take(count)
            .ToList();

    public static void Save()
    {
        if (_timer == null) return; // never started: nothing to write over the saved data
        try
        {
            var oldest = Key(DateTime.Today.AddDays(-DaysKept));
            foreach (var day in _days.Keys.Where(d => string.CompareOrdinal(d, oldest) < 0).ToList()) _days.Remove(day);

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            SharedFile.WriteAllText(FilePath, JsonSerializer.Serialize(_days));
        }
        catch
        {
            // Tried again at the next save.
        }
    }

    private static void Sample()
    {
        var now = Environment.TickCount64;
        var elapsed = TimeSpan.FromMilliseconds(now - _lastTick);
        _lastTick = now;

        // A long gap means the PC was asleep: that is not screen time.
        if (elapsed < Interval * 4 && IdleTime() < IdleLimit && ForegroundApp(out var exe) is { } app)
        {
            var key = Key(DateTime.Today);
            if (!_days.TryGetValue(key, out var apps)) _days[key] = apps = new Dictionary<string, double>();
            apps[app] = apps.GetValueOrDefault(app) + elapsed.TotalSeconds;
            // A renamed app still counts under the name written inside its .exe.
            var counted = LimitedExes.Contains(exe) ? exe : OriginalNames.GetValueOrDefault(exe);
            if (counted != null && LimitedExes.Contains(counted)) ReportUsage(counted, elapsed.TotalSeconds);
        }

        if (now - _lastSave > 60_000)
        {
            _lastSave = now;
            Save();
            MinutePassed?.Invoke();
        }
    }

    private static async void ReportUsage(string exe, double seconds)
    {
        try
        {
            await App.ServiceClient.SendAsync(new IpcMessage { Command = IpcCommand.ReportUsage, Exe = exe, Seconds = seconds });
        }
        catch
        {
            // Service unreachable: these seconds are lost, nothing more.
        }
    }

    private static string? ForegroundApp(out string exe)
    {
        exe = string.Empty;
        try
        {
            var window = GetForegroundWindow();
            if (window == IntPtr.Zero) return null;
            GetWindowThreadProcessId(window, out var id);
            if (id == 0) return null;

            using var process = Process.GetProcessById((int)id);
            var name = process.ProcessName;
            exe = name + ".exe";
            if (Ignored.Contains(name)) return null;
            if (DisplayNames.TryGetValue(name, out var known)) return known;

            var display = name;
            try
            {
                var version = process.MainModule?.FileVersionInfo;
                var description = version?.FileDescription;
                if (!string.IsNullOrWhiteSpace(version?.OriginalFilename))
                {
                    // Some programs write their name without « .exe »: the service adds it too.
                    var original = Path.GetFileName(version.OriginalFilename.Trim());
                    OriginalNames[exe] = original.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? original : original + ".exe";
                }
                if (!string.IsNullOrWhiteSpace(description)) display = description.Trim();
            }
            catch
            {
                // Elevated apps hide their details; the process name is enough.
            }
            return DisplayNames[name] = display;
        }
        catch
        {
            return null; // the app closed meanwhile
        }
    }

    private static TimeSpan IdleTime()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info)
            ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time))
            : TimeSpan.Zero;
    }

    /// <summary>Null when there is nothing to read.</summary>
    private static Dictionary<string, Dictionary<string, double>>? Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, double>>>(SharedFile.ReadAllText(FilePath));
        }
        catch
        {
            // Unreadable file: start counting afresh.
        }
        return null;
    }

    private static string Key(DateTime day) =>
        day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
