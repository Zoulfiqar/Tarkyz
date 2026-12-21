using System.Collections.Generic;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Models;

namespace Tarkyz.Core.Ipc;

public enum IpcCommand
{
    GetRules,
    CreateRule,
    UpdateRule,
    DeleteRule,
    SetEnabled,
    StartManualSession,
    RequestEmergencyUnlock,
    GetPendingEmergencyUnlock,
    ConfirmEmergencyUnlock,
    Ping,
    // Sent as numbers: new commands go at the end.
    StopManualSession,
    ReportUsage,
    GetBlockedSites,
    ReportSiteUsage
}

/// <summary>Single envelope type exchanged over the named pipe in both directions.
/// Only the fields relevant to the specific Command are populated.</summary>
public class IpcMessage
{
    public IpcCommand Command { get; set; }

    public bool Success { get; set; } = true;

    /// <summary>Human-readable error/status, e.g. "DeniedStrictModeActive".</summary>
    public string? ResultCode { get; set; }

    public BlockRule? Rule { get; set; }

    public List<BlockRule>? Rules { get; set; }

    public string? RuleId { get; set; }

    public bool? Enabled { get; set; }

    public int? DurationMinutes { get; set; }

    public EmergencyUnlock? EmergencyUnlock { get; set; }

    public string? Code { get; set; }

    /// <summary>With ReportUsage: the app in front (its .exe) and for how many seconds.
    /// With GetBlockedSites: the browser asking, through its extension.</summary>
    public string? Exe { get; set; }

    public double? Seconds { get; set; }

    /// <summary>With GetRules: open apps about to be closed, so the UI can warn the user.</summary>
    public List<AppClosing>? Closing { get; set; }

    /// <summary>With GetBlockedSites: for the browser extension.</summary>
    public List<BlockedSite>? Sites { get; set; }

    /// <summary>With GetBlockedSites: the rule that blocks adult sites right now, if any. The extension
    /// recognises those that are not in <see cref="Sites"/> by their address.</summary>
    public BlockedSite? Adult { get; set; }

    /// <summary>With GetBlockedSites: open sites whose time the extension counts.</summary>
    public List<LimitedSite>? Limited { get; set; }

    /// <summary>With GetBlockedSites: the exam in progress, if any.</summary>
    public ExamMode? Exam { get; set; }

    /// <summary>With ReportSiteUsage: the site in front, for <see cref="Seconds"/>.</summary>
    public string? Domain { get; set; }
}

public class AppClosing
{
    public string Exe { get; set; } = string.Empty;
    public int SecondsLeft { get; set; }
}
