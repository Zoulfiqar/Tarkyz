using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;
using Tarkyz.Core.Storage;
using Tarkyz.Core.Strict;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Tarkyz.Service;

/// <summary>
/// The Service's main loop. Everything that actually enforces a block (hosts file,
/// process killing) happens here, on a short tick, so that:
///   - a newly-started blocked app is killed within ~1 second, not just at rule creation
///   - a hand-edit of the hosts file during a strict session is reverted automatically
///   - a rule's schedule transitions (active -> inactive) are picked up promptly
/// The UI never does any enforcement itself; it only ever asks this Worker to do things,
/// via the named pipe, which is what makes Strict Mode meaningful.
/// </summary>
public class Worker : BackgroundService
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(2);

    private readonly ILogger<Worker> _logger;
    private readonly RuleStore _store;
    private readonly RuleEngine _ruleEngine;
    private readonly EmergencyManager _emergencyManager;
    private readonly HostsFileBlocker _hostsBlocker;
    private readonly ProcessWatcher _processWatcher;

    private readonly AppSettings _settings;
    private readonly RequestHandler _requests;

    private long _lastFallbackCount;

    public Worker(ILogger<Worker> logger)
    {
        _logger = logger;
        // Rules are changed through the app, not by editing their file.
        DataFolder.Protect(RuleStore.DefaultFolder);
        _store = new RuleStore();
        _ruleEngine = new RuleEngine(_store);
        _emergencyManager = new EmergencyManager(_store);
        _hostsBlocker = new HostsFileBlocker();
        _processWatcher = new ProcessWatcher();
        _settings = _store.LoadSettings();
        _requests = new RequestHandler(_ruleEngine, _emergencyManager, _settings, _processWatcher.GetClosing);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Tarkyz service starting.");

        _processWatcher.ProcessBlocked += name => _logger.LogInformation("Blocked launch of {Process}", name);
        _processWatcher.ClosingSoon += OnAppClosingSoon;

        var pipeServer = new PipeServer(_settings.PipeName, _requests.HandleAsync, IsTarkyzApp);
        var pipeTask = pipeServer.RunAsync(stoppingToken);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    ApplyEnforcementTick();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Enforcement tick failed.");
                }

                await Task.Delay(TickInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
        finally
        {
            await pipeTask;
            Shutdown();
        }
    }

    /// <summary>Recomputes, from scratch, which apps/domains should currently be blocked
    /// across ALL active rules, and applies that to the hosts file / process watcher.
    /// Idempotent by design so it can run safely every tick.</summary>
    private void ApplyEnforcementTick()
    {
        StartWatcher();
        CountWithoutUi();

        _ruleEngine.ResumeDue();
        var rules = _store.LoadRules();
        var locked = rules.Any(RuleEngine.IsLocked);
        var clockTrusted = Clock.Guard(locked);
        if (!clockTrusted && _clockTrusted) _logger.LogWarning("Clock change ignored while a strict rule is locked.");
        _clockTrusted = clockTrusted;
        if (locked) KeepWatchdogRunning();

        var activeRules = rules.Where(RuleEngine.IsActiveNow).ToList();

        var allBlockedDomains = activeRules
            .SelectMany(r => r.BlockAdult ? r.BlockedDomains.Concat(AdultSites.Domains) : r.BlockedDomains).Distinct();
        try
        {
            _hostsBlocker.ApplyBlockedDomains(allBlockedDomains);
        }
        catch (Exception ex)
        {
            // Apps must still be blocked if, say, an antivirus holds the hosts file.
            _logger.LogWarning(ex, "Could not update the hosts file.");
        }

        var allBlockedApps = activeRules.SelectMany(r => r.BlockedApps).Concat(ExamBrowsers(activeRules)).Distinct();
        _processWatcher.Enforce(allBlockedApps);

    }

    /// <summary>Browsers seen open, and since when.</summary>
    private readonly Dictionary<string, long> _browsersOpen = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>In exam mode, a browser whose extension does not speak to Tarkyz is closed (after the
    /// usual warning): otherwise any other browser would open every site.</summary>
    private List<string> ExamBrowsers(List<BlockRule> activeRules)
    {
        if (!activeRules.Any(r => r.IsExam))
        {
            _browsersOpen.Clear();
            return new List<string>();
        }

        var now = Environment.TickCount64;
        var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    var exe = process.ProcessName + ".exe";
                    if (process.SessionId != 0 && ExamMode.Browsers.Contains(exe)) open.Add(exe);
                }
                catch { /* it exited while being read */ }
            }
        }
        foreach (var gone in _browsersOpen.Keys.Where(b => !open.Contains(b)).ToList()) _browsersOpen.Remove(gone);
        foreach (var exe in open) _browsersOpen.TryAdd(exe, now);
        return ExamMode.BrowsersToClose(_browsersOpen, _requests.BrowsersHeard, now);
    }

    private long _nextWatcherStart;

    /// <summary>WMI may not be ready yet when Windows starts. Until it is, apps are still closed, only
    /// up to two seconds later.</summary>
    private void StartWatcher()
    {
        if (Environment.TickCount64 < _nextWatcherStart) return;
        _nextWatcherStart = Environment.TickCount64 + 30_000;
        try
        {
            _processWatcher.Start();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not watch new processes; trying again later.");
        }
    }

    /// <summary>Only the installed Tarkyz.exe may send requests: its folder is protected by Windows,
    /// so another program cannot take its place. (Run from a development folder, anything goes.)</summary>
    private static bool IsTarkyzApp(int processId)
    {
        var app = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "App", "Tarkyz.exe"));
        if (!File.Exists(app)) return true;
        try
        {
            using var process = Process.GetProcessById(processId);
            return string.Equals(process.MainModule?.FileName, app, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private bool _clockTrusted = true;
    private long _lastWatchdogCheck;

    /// <summary>The watchdog restarts this service; while a strict rule is locked, the reverse holds too.
    /// Installing and uninstalling disable both services first, so this never gets in their way.</summary>
    private void KeepWatchdogRunning()
    {
        var now = Environment.TickCount64;
        if (now - _lastWatchdogCheck < 10_000) return;
        _lastWatchdogCheck = now;
        try
        {
            using var watchdog = new System.ServiceProcess.ServiceController("TarkyzWatchdog");
            if (watchdog.Status == System.ServiceProcess.ServiceControllerStatus.Stopped) watchdog.Start();
        }
        catch
        {
            // Not installed, or disabled by an administrator.
        }
    }

    /// <summary>The UI shows its own countdown; without it, fall back to a Windows message.</summary>
    private void OnAppClosingSoon(string exe, int sessionId)
    {
        _logger.LogInformation("{Process} is open and now blocked: closing it soon.", exe);
        if (Environment.TickCount64 - _requests.LastUiPoll < 15_000) return;

        var seconds = (int)ProcessWatcher.WarningDelay.TotalSeconds;
        var name = Path.GetFileNameWithoutExtension(exe);
        // The service has no user language of its own: Windows' language decides.
        var french = System.Globalization.CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "fr";
        SessionMessage.Show(sessionId, french
            ? $"{name} va se fermer dans {seconds} secondes. Enregistre ton travail."
            : $"{name} will close in {seconds} seconds. Save your work.", seconds);
    }

    /// <summary>Quitting the UI must not be a way around daily limits: without it, an app counts
    /// for as long as it is open.</summary>
    private void CountWithoutUi()
    {
        const int every = 10;
        var now = Environment.TickCount64;
        if (now - _requests.LastUiPoll < 30_000 || now - _lastFallbackCount < every * 1000) return;
        _lastFallbackCount = now;
        if (!_store.LoadRules().Any(r => r.Enabled && r.DailyLimitMinutes != null)) return;

        var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try { open.Add(process.ProcessName + ".exe"); }
                catch { /* it exited while being read */ }
            }
        }
        _ruleEngine.AddUsage(open, every);
    }

    private void Shutdown()
    {
        _processWatcher.Dispose();
        // Deliberately NOT clearing the hosts file on shutdown:
        // if the service crashes or the machine is restarting while a strict rule is
        // active, the block should stay in effect. The next enforcement tick after
        // restart will re-apply (or correctly lift) the right state from rules.json.
        _logger.LogInformation("Tarkyz service stopped.");
    }
}
