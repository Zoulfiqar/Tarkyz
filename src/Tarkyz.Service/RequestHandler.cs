using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;
using Tarkyz.Core.Strict;

namespace Tarkyz.Service;

/// <summary>
/// Answers the app's requests over the named pipe. Every request is checked here: the app only
/// asks, the rule engine and the emergency flow decide.
/// </summary>
public class RequestHandler
{
    private readonly RuleEngine _ruleEngine;
    private readonly EmergencyManager _emergencyManager;
    private readonly AppSettings _settings;
    private readonly Func<List<AppClosing>> _closing;
    private readonly Func<long> _ticks;

    /// <summary>Last time the UI asked for the rules (it does every 5 s): tells whether it is running.</summary>
    private long _lastUiPoll = long.MinValue / 2;

    private readonly object _usageLock = new();
    private long _lastUsageReport;
    private long _lastSiteReport;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _browsers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>When each browser's extension last asked for the blocked sites: in exam mode, the
    /// others are closed.</summary>
    public IReadOnlyDictionary<string, long> BrowsersHeard => _browsers;

    private ExamMode? HeardFrom(string? browser)
    {
        if (browser != null && ExamMode.Browsers.Contains(browser)) _browsers[browser] = _ticks();
        return ExamMode.From(_ruleEngine.GetAll());
    }

    /// <param name="closing">Open apps about to be closed, sent with the rules.</param>
    /// <param name="ticks">Steady milliseconds; Environment.TickCount64 when not given.</param>
    public RequestHandler(RuleEngine ruleEngine, EmergencyManager emergencyManager, AppSettings settings,
        Func<List<AppClosing>> closing, Func<long>? ticks = null)
    {
        _ruleEngine = ruleEngine;
        _emergencyManager = emergencyManager;
        _settings = settings;
        _closing = closing;
        _ticks = ticks ?? (() => Environment.TickCount64);
    }

    /// <summary>When the UI last asked for the rules, in the same milliseconds as <c>ticks</c>.</summary>
    public long LastUiPoll => Interlocked.Read(ref _lastUiPoll);

    public Task<IpcMessage> HandleAsync(IpcMessage request)
    {
        IpcMessage response = request.Command switch
        {
            IpcCommand.Ping => new IpcMessage { Command = request.Command, Success = true },

            IpcCommand.GetRules => BuildRulesResponse(),

            // For the browser extension: unlike GetRules, does not mean that the app is open.
            IpcCommand.GetBlockedSites => new IpcMessage
            {
                Command = request.Command,
                Exam = HeardFrom(request.Exe),
                Sites = BlockedSite.From(_ruleEngine.GetAll()),
                Adult = BlockedSite.AdultFrom(_ruleEngine.GetAll()),
                Limited = LimitedSite.From(_ruleEngine.GetAll())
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

            IpcCommand.ReportSiteUsage when request.Domain != null && request.Seconds.HasValue =>
                CountSiteUsage(request.Domain, request.Seconds.Value),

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

    private IpcMessage BuildRulesResponse()
    {
        Interlocked.Exchange(ref _lastUiPoll, _ticks());
        return new IpcMessage
        {
            Command = IpcCommand.GetRules,
            Rules = _ruleEngine.GetAll(),
            Closing = _closing()
        };
    }

    /// <summary>The UI says which app is in front. Never counts more than the time that really went by
    /// (two UIs open, for instance).</summary>
    private IpcMessage CountUsage(string exe, double seconds)
    {
        lock (_usageLock)
        {
            var now = _ticks();
            var elapsed = (now - _lastUsageReport) / 1000.0;
            _lastUsageReport = now;
            seconds = Math.Clamp(seconds, 0, Math.Min(20, elapsed + 1));
        }
        _ruleEngine.AddUsage(new[] { exe }, seconds);
        return new IpcMessage { Command = IpcCommand.ReportUsage };
    }

    /// <summary>Like CountUsage, for the browser: time can only be added, never more than has passed.</summary>
    private IpcMessage CountSiteUsage(string domain, double seconds)
    {
        lock (_usageLock)
        {
            var now = _ticks();
            var elapsed = (now - _lastSiteReport) / 1000.0;
            _lastSiteReport = now;
            seconds = Math.Clamp(seconds, 0, Math.Min(20, elapsed + 1));
        }
        _ruleEngine.AddSiteUsage(domain, seconds);
        return new IpcMessage { Command = IpcCommand.ReportSiteUsage };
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
            // disable a currently-locked strict rule. It comes back once this block is over.
            _ruleEngine.Lift(ruleId);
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
