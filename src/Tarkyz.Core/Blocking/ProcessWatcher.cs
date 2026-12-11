using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using Tarkyz.Core.Ipc;

namespace Tarkyz.Core.Blocking;

/// <summary>
/// Keeps blocked apps closed:
///   - an app launched while it is blocked is killed at once, through WMI (Win32_ProcessStartTrace);
///   - an app that was already open when it became blocked gets <see cref="WarningDelay"/>
///     first, so the user can be warned and save their work.
/// Requires administrator/SYSTEM rights - this only works reliably when hosted in the
/// Service, not the UI.
/// </summary>
public class ProcessWatcher : IDisposable
{
    public static readonly TimeSpan WarningDelay = TimeSpan.FromSeconds(60);

    // Killing these would crash Windows, end the session or stop Tarkyz itself.
    private static readonly HashSet<string> NeverKill = new(StringComparer.OrdinalIgnoreCase)
    {
        "system.exe", "idle.exe", "registry.exe", "secure system.exe", "memory compression.exe",
        "smss.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "services.exe", "lsass.exe", "lsaiso.exe",
        "svchost.exe", "fontdrvhost.exe", "dwm.exe", "sihost.exe", "explorer.exe", "logonui.exe",
        "userinit.exe", "ctfmon.exe", "taskhostw.exe", "runtimebroker.exe", "spoolsv.exe", "conhost.exe",
        "dllhost.exe", "wmiprvse.exe", "msmpeng.exe", "audiodg.exe",
        // Windows' own screens, updates and protection: no program may have Tarkyz close them.
        "taskmgr.exe", "consent.exe", "smartscreen.exe", "securityhealthsystray.exe", "securityhealthservice.exe",
        "securityhealthhost.exe", "sechealthui.exe", "nissrv.exe", "mssense.exe", "systemsettings.exe",
        "applicationframehost.exe", "shellexperiencehost.exe", "startmenuexperiencehost.exe", "shellhost.exe",
        "searchhost.exe", "textinputhost.exe", "lockapp.exe", "credentialuibroker.exe", "msiexec.exe",
        "trustedinstaller.exe", "tiworker.exe", "wudfhost.exe", "rundll32.exe", "taskhostex.exe",
        "tarkyz.exe", "tarkyzservice.exe", "tarkyzwatchdog.exe"
    };

    public static bool IsProtected(string exe) => NeverKill.Contains(NormalizeExeName(exe));

    private ManagementEventWatcher? _watcher;
    private readonly object _lock = new();
    private HashSet<string> _blockedExeNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Open apps that will be closed, with the time (Environment.TickCount64) it happens.</summary>
    private readonly Dictionary<string, long> _closingAt = new(StringComparer.OrdinalIgnoreCase);

    public event Action<string>? ProcessBlocked;

    /// <summary>Raised once when an open app becomes blocked: executable name, Windows session.</summary>
    public event Action<string, int>? ClosingSoon;

    public void Start()
    {
        if (_watcher != null) return;

        // Win32_ProcessStartTrace fires near-instantly on process creation, much faster
        // than polling Process.GetProcesses(). It requires elevated privileges.
        var watcher = new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_ProcessStartTrace"));
        watcher.EventArrived += OnProcessStarted;
        try
        {
            watcher.Start();
        }
        catch
        {
            watcher.Dispose();
            throw;
        }
        _watcher = watcher;
    }

    public void Stop()
    {
        if (_watcher == null) return;
        _watcher.EventArrived -= OnProcessStarted;
        _watcher.Stop();
        _watcher.Dispose();
        _watcher = null;
    }

    /// <summary>Called on every service tick with the apps that must be blocked right now.</summary>
    public void Enforce(IEnumerable<string> exeNames)
    {
        var blocked = exeNames.Select(NormalizeExeName)
            .Where(name => !NeverKill.Contains(name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var all = blocked.Count == 0 ? Array.Empty<Process>() : Process.GetProcesses();
        try
        {
            var running = new List<(string Exe, Process Process)>();
            foreach (var process in all)
            {
                try
                {
                    var name = NormalizeExeName(process.ProcessName);
                    // Session 0 is where Windows services run, antivirus included: never touched.
                    if (NeverKill.Contains(name) || SessionOf(process) == 0) continue;
                    var exe = blocked.Contains(name) ? name : OriginalName(process, name);
                    if (exe != null && blocked.Contains(exe)) running.Add((exe, process));
                }
                catch
                {
                    // It exited while being read.
                }
            }
            foreach (var gone in _originalNames.Keys.Except(all.Select(p => p.Id)).ToList()) _originalNames.Remove(gone);

            var runningNames = running.Select(r => r.Exe).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var newlyClosing = new List<(string Exe, int Session)>();
            var toKill = new List<(string Exe, Process Process)>();

            lock (_lock)
            {
                var now = Environment.TickCount64;

                // Forget apps that were closed meanwhile or are no longer blocked.
                foreach (var name in _closingAt.Keys.Where(n => !runningNames.Contains(n)).ToList())
                    _closingAt.Remove(name);

                foreach (var (exe, process) in running)
                {
                    if (!_blockedExeNames.Contains(exe) && _closingAt.TryAdd(exe, now + (long)WarningDelay.TotalMilliseconds))
                        newlyClosing.Add((exe, SessionOf(process)));

                    if (!_closingAt.TryGetValue(exe, out var deadline) || deadline <= now)
                        toKill.Add((exe, process));
                }

                foreach (var (exe, _) in toKill) _closingAt.Remove(exe);
                _blockedExeNames = blocked;
            }

            foreach (var (exe, session) in newlyClosing) ClosingSoon?.Invoke(exe, session);
            foreach (var (exe, process) in toKill) TryKill(process, exe);
        }
        finally
        {
            foreach (var process in all) process.Dispose();
        }
    }

    /// <summary>Process id → its name, and the name its maker wrote inside the .exe.</summary>
    private readonly Dictionary<int, (string Name, string? Original)> _originalNames = new();

    /// <summary>The name written inside the .exe: renaming steam.exe to work.exe does not change it.
    /// Programs that belong to Windows are left alone.</summary>
    private string? OriginalName(Process process, string name)
    {
        if (_originalNames.TryGetValue(process.Id, out var known) && known.Name == name) return known.Original;

        string? original = null;
        try
        {
            var path = process.MainModule?.FileName;
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + Path.DirectorySeparatorChar;
            if (path != null && !path.StartsWith(windows, StringComparison.OrdinalIgnoreCase))
            {
                var written = FileVersionInfo.GetVersionInfo(path).OriginalFilename;
                if (!string.IsNullOrWhiteSpace(written)) original = NormalizeExeName(written.Trim());
            }
        }
        catch
        {
            // Protected by Windows, or already gone.
        }
        _originalNames[process.Id] = (name, original);
        return original;
    }

    /// <summary>Apps currently in their warning delay, for the UI to announce.</summary>
    public List<AppClosing> GetClosing()
    {
        lock (_lock)
        {
            var now = Environment.TickCount64;
            return _closingAt
                .Select(c => new AppClosing
                {
                    Exe = c.Key,
                    SecondsLeft = (int)Math.Max(0, Math.Ceiling((c.Value - now) / 1000.0))
                })
                .ToList();
        }
    }

    private void OnProcessStarted(object sender, EventArrivedEventArgs e)
    {
        try
        {
            var processName = e.NewEvent.Properties["ProcessName"]?.Value?.ToString();
            if (string.IsNullOrEmpty(processName)) return;
            var exe = NormalizeExeName(processName);

            lock (_lock)
            {
                // During the warning delay, the app may still start helper processes of
                // its own (browsers do it all the time): leave it alone until the end.
                if (!_blockedExeNames.Contains(exe) || _closingAt.ContainsKey(exe)) return;
            }

            using var process = Process.GetProcessById(Convert.ToInt32(e.NewEvent.Properties["ProcessID"].Value));
            // Checked again: the number may already belong to another program.
            if (SessionOf(process) == 0 || !NormalizeExeName(process.ProcessName).Equals(exe, StringComparison.OrdinalIgnoreCase)) return;
            TryKill(process, exe);
        }
        catch
        {
            // Never let a malformed WMI event, or a process already gone, crash the watcher.
        }
    }

    private void TryKill(Process process, string exe)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            ProcessBlocked?.Invoke(exe);
        }
        catch
        {
            // Process may have already exited, or access was denied; nothing more to do here.
        }
    }

    private static int SessionOf(Process process)
    {
        try { return process.SessionId; }
        catch { return 0; }
    }

    private static string NormalizeExeName(string name)
    {
        var fileName = Path.GetFileName(name);
        return fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? fileName
            : fileName + ".exe";
    }

    public void Dispose()
    {
        Stop();
    }
}
