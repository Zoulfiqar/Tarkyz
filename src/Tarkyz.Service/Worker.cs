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

    private AppSettings _settings;

    /// <summary>Last time the UI asked for the rules (it does every 5 s): tells whether it is running.</summary>
    private long _lastUiPoll = long.MinValue / 2;

    private readonly object _usageLock = new();
    private long _lastUsageReport;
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
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Tarkyz service starting.");

        _processWatcher.ProcessBlocked += name => _logger.LogInformation("Blocked launch of {Process}", name);
        _processWatcher.ClosingSoon += OnAppClosingSoon;

        var pipeServer = new PipeServer(_settings.PipeName, HandleRequestAsync, IsTarkyzApp);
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

        var rules = _store.LoadRules();
        var locked = rules.Any(RuleEngine.IsLocked);
        var clockTrusted = Clock.Guard(locked);
        if (!clockTrusted && _clockTrusted) _logger.LogWarning("Clock change ignored while a strict rule is locked.");
        _clockTrusted = clockTrusted;
        if (locked) KeepWatchdogRunning();

        var activeRules = rules.Where(RuleEngine.IsActiveNow).ToList();

        var allBlockedDomains = activeRules.SelectMany(r => r.BlockedDomains).Distinct();
        try
        {
            _hostsBlocker.ApplyBlockedDomains(allBlockedDomains);
        }
        catch (Exception ex)
        {
            // Apps must still be blocked if, say, an antivirus holds the hosts file.
            _logger.LogWarning(ex, "Could not update the hosts file.");
        }

        var allBlockedApps = activeRules.SelectMany(r => r.BlockedApps).Distinct();
        _processWatcher.Enforce(allBlockedApps);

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
        if (Environment.TickCount64 - Interlocked.Read(ref _lastUiPoll) < 15_000) return;

        var seconds = (int)ProcessWatcher.WarningDelay.TotalSeconds;
        SessionMessage.Show(sessionId,
            $"{Path.GetFileNameWithoutExtension(exe)} va se fermer dans {seconds} secondes. Enregistre ton travail.", seconds);
    }

    /// <summary>The UI says which app is in front. Never counts more than the time that really went by
    /// (two UIs open, for instance).</summary>
    private IpcMessage CountUsage(string exe, double seconds)
    {
        lock (_usageLock)
        {
            var now = Environment.TickCount64;
            var elapsed = (now - _lastUsageReport) / 1000.0;
            _lastUsageReport = now;
            seconds = Math.Clamp(seconds, 0, Math.Min(20, elapsed + 1));
        }
        _ruleEngine.AddUsage(new[] { exe }, seconds);
        return new IpcMessage { Command = IpcCommand.ReportUsage };
    }

    /// <summary>Quitting the UI must not be a way around daily limits: without it, an app counts
    /// for as long as it is open.</summary>
    private void CountWithoutUi()
    {
        const int every = 10;
        var now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _lastUiPoll) < 30_000 || now - _lastFallbackCount < every * 1000) return;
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

    private IpcMessage BuildRulesResponse()
    {
        Interlocked.Exchange(ref _lastUiPoll, Environment.TickCount64);
        return new IpcMessage
        {
            Command = IpcCommand.GetRules,
            Rules = _ruleEngine.GetAll(),
            Closing = _processWatcher.GetClosing()
        };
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

    private Task<IpcMessage> HandleRequestAsync(IpcMessage request)
    {
        IpcMessage response = request.Command switch
        {
            IpcCommand.Ping => new IpcMessage { Command = request.Command, Success = true },

            IpcCommand.GetRules => BuildRulesResponse(),

            // For the browser extension: unlike GetRules, does not mean that the app is open.
            IpcCommand.GetBlockedSites => new IpcMessage
            {
                Command = request.Command,
                Sites = BlockedSite.From(_ruleEngine.GetAll())
            },

            IpcCommand.CreateRule when request.Rule != null => new IpcMessage
            {
                Command = request.Command,
                Rule = _ruleEngine.Create(request.Rule)
            },

            IpcCommand.UpdateRule when request.Rule != null => BuildMutationResponse(
                request, _ruleEngine.Update(request.Rule)),

            IpcCommand.DeleteRule when request.RuleId != null => BuildMutationResponse(
                request, _ruleEngine.Delete(request.RuleId)),

            IpcCommand.SetEnabled when request.RuleId != null && request.Enabled.HasValue => BuildMutationResponse(
                request, _ruleEngine.SetEnabled(request.RuleId, request.Enabled.Value)),

            IpcCommand.StartManualSession when request.RuleId != null => BuildMutationResponse(
                request, _ruleEngine.StartManualSession(
                    request.RuleId, TimeSpan.FromMinutes(request.DurationMinutes ?? 60))),

            IpcCommand.StopManualSession when request.RuleId != null => BuildMutationResponse(
                request, _ruleEngine.StopManualSession(request.RuleId)),

            IpcCommand.ReportUsage when request.Exe != null && request.Seconds.HasValue =>
                CountUsage(request.Exe, request.Seconds.Value),

            IpcCommand.RequestEmergencyUnlock when request.RuleId != null => HandleEmergencyRequest(request.RuleId),

            IpcCommand.GetPendingEmergencyUnlock when request.RuleId != null => new IpcMessage
            {
                Command = request.Command,
                EmergencyUnlock = WithoutEarlyCode(_emergencyManager.GetPending(request.RuleId))
            },

            IpcCommand.ConfirmEmergencyUnlock when request.RuleId != null && request.Code != null =>
                HandleEmergencyConfirm(request.RuleId, request.Code),

            _ => new IpcMessage { Command = request.Command, Success = false, ResultCode = "InvalidRequest" }
        };

        return Task.FromResult(response);
    }

    private IpcMessage HandleEmergencyRequest(string ruleId)
    {
        // Not "just in case": only for a rule that is locked right now.
        if (!_ruleEngine.GetAll().Any(r => r.Id == ruleId && RuleEngine.IsLocked(r)))
            return new IpcMessage { Command = IpcCommand.RequestEmergencyUnlock, Success = false, ResultCode = "NotLocked" };

        var result = _emergencyManager.RequestUnlock(ruleId, _settings.Emergency, out var unlock);
        return new IpcMessage
        {
            Command = IpcCommand.RequestEmergencyUnlock,
            Success = result == EmergencyRequestResult.Started || result == EmergencyRequestResult.AlreadyPending,
            ResultCode = result.ToString(),
            EmergencyUnlock = WithoutEarlyCode(unlock)
        };
    }

    /// <summary>The code only leaves the service once the wait is over.</summary>
    private static EmergencyUnlock? WithoutEarlyCode(EmergencyUnlock? unlock) =>
        unlock == null || Clock.UtcNow >= unlock.CodeAvailableUtc
            ? unlock
            : new EmergencyUnlock
            {
                RuleId = unlock.RuleId,
                RequestedUtc = unlock.RequestedUtc,
                CodeAvailableUtc = unlock.CodeAvailableUtc
            };

    private IpcMessage HandleEmergencyConfirm(string ruleId, string code)
    {
        var result = _emergencyManager.ConfirmUnlock(ruleId, code);

        if (result == EmergencyConfirmResult.Success)
        {
            // The whole point of the emergency flow: this is the ONE path that may
            // disable a currently-locked strict rule.
            _ruleEngine.SetEnabled(ruleId, enabled: false, emergencyOverride: true);
        }

        return new IpcMessage
        {
            Command = IpcCommand.ConfirmEmergencyUnlock,
            Success = result == EmergencyConfirmResult.Success,
            ResultCode = result.ToString()
        };
    }

    private static IpcMessage BuildMutationResponse(IpcMessage request, RuleMutationResult result)
    {
        return new IpcMessage
        {
            Command = request.Command,
            Success = result == RuleMutationResult.Success,
            ResultCode = result.ToString()
        };
    }
}
