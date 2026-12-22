using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.CompilerServices;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Models;
using Tarkyz.Core.Storage;

namespace Tarkyz.Core.Strict;

public enum RuleMutationResult
{
    Success,
    DeniedStrictModeActive,
    NotFound
}

/// <summary>
/// Owns rule CRUD and enforces the Strict Mode guarantee: while a rule with StrictMode=true
/// is currently active (manual session or schedule window), it cannot be disabled, deleted,
/// or have its StrictMode/BlockedApps/BlockedDomains/Schedule weakened - except through the
/// EmergencyManager flow. This class is only ever called from the Service process.
/// </summary>
public class RuleEngine
{
    private readonly RuleStore _store;

    public RuleEngine(RuleStore store)
    {
        _store = store;
    }

    public List<BlockRule> GetAll() => _store.LoadRules();

    [MethodImpl(MethodImplOptions.Synchronized)]
    public BlockRule Create(BlockRule rule)
    {
        var rules = _store.LoadRules();
        if (rules.Count >= RuleGuard.MaxRules) throw new InvalidOperationException("Too many rules.");

        RuleGuard.Clean(rule);
        rule.ManuallyActive = false;
        rule.ManualSessionStartedUtc = null;
        rule.ManualSessionEndsUtc = null;
        rule.ResumeUtc = null;
        // Always assign a fresh id server-side so a client can't create a duplicate of a
        // locked rule's id and confuse later lookups.
        rule.Id = Guid.NewGuid().ToString("N");
        rule.UsedSeconds = 0;
        rule.UsedDay = null;
        rule.CreatedUtc = Clock.UtcNow;
        rules.Add(rule);
        _store.SaveRules(rules);
        return rule;
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    public RuleMutationResult Delete(string ruleId, bool emergencyOverride = false)
    {
        var rules = _store.LoadRules();
        var rule = rules.FirstOrDefault(r => r.Id == ruleId);
        if (rule == null) return RuleMutationResult.NotFound;

        if (IsLocked(rule) && !emergencyOverride)
            return RuleMutationResult.DeniedStrictModeActive;

        rules.Remove(rule);
        _store.SaveRules(rules);
        return RuleMutationResult.Success;
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    public RuleMutationResult SetEnabled(string ruleId, bool enabled, bool emergencyOverride = false)
    {
        var rules = _store.LoadRules();
        var rule = rules.FirstOrDefault(r => r.Id == ruleId);
        if (rule == null) return RuleMutationResult.NotFound;

        // Turning a rule ON is always allowed. Turning it OFF while it is actively
        // locked requires the emergency override.
        if (!enabled && IsLocked(rule) && !emergencyOverride)
            return RuleMutationResult.DeniedStrictModeActive;

        rule.Enabled = enabled;
        rule.ResumeUtc = null;
        if (!enabled)
        {
            rule.ManuallyActive = false;
            rule.ManualSessionEndsUtc = null;
        }

        _store.SaveRules(rules);
        return RuleMutationResult.Success;
    }

    /// <summary>The emergency exit: turns the rule off, even locked, but only for the block in
    /// progress. The service turns it back on afterwards (see <see cref="ResumeDue"/>).</summary>
    [MethodImpl(MethodImplOptions.Synchronized)]
    public RuleMutationResult Lift(string ruleId)
    {
        var rules = _store.LoadRules();
        var rule = rules.FirstOrDefault(r => r.Id == ruleId);
        if (rule == null) return RuleMutationResult.NotFound;

        rule.ResumeUtc = EndOfBlockUtc(rule);
        rule.Enabled = false;
        rule.ManuallyActive = false;
        rule.ManualSessionEndsUtc = null;
        _store.SaveRules(rules);
        return RuleMutationResult.Success;
    }

    /// <summary>When the block in progress, or the one about to start, is over: 24 hours at most, so
    /// that one emergency does not undo a permanent rule for good.</summary>
    private static DateTime EndOfBlockUtc(BlockRule rule)
    {
        var latest = Clock.UtcNow.AddHours(24);
        var ends = new List<DateTime?>();
        if (IsActiveNow(rule)) ends.Add(ActiveUntil(rule));

        var soon = Clock.Now.AddHours(1);
        if (rule.Schedule is { } s && s.IsActiveAt(soon)) ends.Add(ScheduleEnd(s, soon));
        else if (rule.DailyLimitMinutes != null && rule.UsedToday() > TimeSpan.Zero) ends.Add(Clock.Now.Date.AddDays(1));

        if (ends.Count == 0 || ends.Contains(null)) return latest;
        var end = ends.Max()!.Value.ToUniversalTime();
        return end > latest || end <= Clock.UtcNow ? latest : end;
    }

    /// <summary>Turns back on the rules whose emergency is over. Called at every tick of the service.</summary>
    [MethodImpl(MethodImplOptions.Synchronized)]
    public void ResumeDue()
    {
        var rules = _store.LoadRules();
        var due = rules.Where(r => !r.Enabled && r.ResumeUtc <= Clock.UtcNow).ToList();
        if (due.Count == 0) return;
        foreach (var rule in due)
        {
            rule.Enabled = true;
            rule.ResumeUtc = null;
        }
        _store.SaveRules(rules);
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    public RuleMutationResult StartManualSession(string ruleId, TimeSpan duration)
    {
        var rules = _store.LoadRules();
        var rule = rules.FirstOrDefault(r => r.Id == ruleId);
        if (rule == null) return RuleMutationResult.NotFound;

        // A shorter session must not be a way to end a locked one early.
        if (duration < TimeSpan.FromMinutes(1)) duration = TimeSpan.FromMinutes(1);
        if (duration > TimeSpan.FromHours(24)) duration = TimeSpan.FromHours(24);
        var ends = Clock.UtcNow.Add(duration);
        if (IsLocked(rule) && IsInManualSession(rule)
            && (rule.ManualSessionEndsUtc == null || rule.ManualSessionEndsUtc > ends))
            return RuleMutationResult.Success;

        rule.ManuallyActive = true;
        rule.ManualSessionStartedUtc = Clock.UtcNow;
        rule.ManualSessionEndsUtc = ends;
        _store.SaveRules(rules);
        return RuleMutationResult.Success;
    }

    /// <summary>Ends a manual session early; refused while the rule is locked.</summary>
    [MethodImpl(MethodImplOptions.Synchronized)]
    public RuleMutationResult StopManualSession(string ruleId)
    {
        var rules = _store.LoadRules();
        var rule = rules.FirstOrDefault(r => r.Id == ruleId);
        if (rule == null) return RuleMutationResult.NotFound;
        if (IsLocked(rule)) return RuleMutationResult.DeniedStrictModeActive;

        rule.ManuallyActive = false;
        rule.ManualSessionStartedUtc = null;
        rule.ManualSessionEndsUtc = null;
        _store.SaveRules(rules);
        return RuleMutationResult.Success;
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    public RuleMutationResult Update(BlockRule updated, bool emergencyOverride = false)
    {
        var rules = _store.LoadRules();
        var existing = rules.FirstOrDefault(r => r.Id == updated.Id);
        if (existing == null) return RuleMutationResult.NotFound;
        RuleGuard.Clean(updated);

        var index = rules.FindIndex(r => r.Id == updated.Id);

        if (IsLocked(existing) && !emergencyOverride)
        {
            // While locked, removing apps/domains is refused outright...
            // For an exam rule, it is the other way round: allowing one more site weakens it.
            var removesSomething =
                !existing.BlockedApps.All(updated.BlockedApps.Contains) ||
                !existing.BlockedDomains.All(updated.BlockedDomains.Contains) ||
                (existing.BlockAdult && !updated.BlockAdult) ||
                (existing.IsExam && (!updated.IsExam || !updated.AllowedDomains.All(existing.AllowedDomains.Contains)));

            if (removesSomething)
                return RuleMutationResult.DeniedStrictModeActive;

            // ...and every other field that could end the lock early (StrictMode, Enabled,
            // Schedule, session end time) is kept as it was. Only the name
            // and ADDITIONAL apps/domains are taken from the update.
            existing.Name = updated.Name;
            existing.BlockedApps = updated.BlockedApps;
            existing.BlockedDomains = updated.BlockedDomains;
            existing.HiddenDomains = updated.HiddenDomains;
            existing.BlockAdult = updated.BlockAdult;
            if (existing.IsExam) existing.AllowedDomains = updated.AllowedDomains;
            _store.SaveRules(rules);
            return RuleMutationResult.Success;
        }

        // The session under way and the time already used today are not the client's to change. On or
        // off goes through SetEnabled: an editor left open must not turn off a rule that came back.
        updated.Enabled = existing.Enabled;
        updated.ResumeUtc = existing.ResumeUtc;
        updated.ManuallyActive = existing.ManuallyActive;
        updated.ManualSessionStartedUtc = existing.ManualSessionStartedUtc;
        updated.ManualSessionEndsUtc = existing.ManualSessionEndsUtc;
        updated.UsedSeconds = existing.UsedSeconds;
        updated.UsedDay = existing.UsedDay;
        updated.CreatedUtc = existing.CreatedUtc;
        rules[index] = updated;
        _store.SaveRules(rules);
        return RuleMutationResult.Success;
    }

    /// <summary>Counts time spent in some apps towards the daily limits of the rules about them.</summary>
    [MethodImpl(MethodImplOptions.Synchronized)]
    public void AddUsage(ICollection<string> exeNames, double seconds)
    {
        if (seconds <= 0 || exeNames.Count == 0) return;

        var rules = _store.LoadRules();
        var today = BlockRule.TodayKey();
        var changed = false;
        foreach (var rule in rules.Where(r => r.Enabled && r.DailyLimitMinutes != null && !r.LimitReached()))
        {
            if (!rule.BlockedApps.Any(a => exeNames.Contains(Path.GetFileName(a), StringComparer.OrdinalIgnoreCase))) continue;

            rule.UsedSeconds = rule.UsedToday().TotalSeconds + seconds; // starts from 0 on a new day
            rule.UsedDay = today;
            changed = true;
        }
        if (changed) _store.SaveRules(rules);
    }

    /// <summary>Counts time spent on a site towards the daily limits of the rules that block it.</summary>
    [MethodImpl(MethodImplOptions.Synchronized)]
    public void AddSiteUsage(string host, double seconds)
    {
        if (seconds <= 0 || DomainName.Clean(host) is not { } clean) return;

        var rules = _store.LoadRules();
        var today = BlockRule.TodayKey();
        var changed = false;
        foreach (var rule in rules.Where(r => r.Enabled && r.DailyLimitMinutes != null && !r.LimitReached()))
        {
            if (!LimitedSite.DomainsOf(rule).Any(domain => clean == domain || SiteCatalog.IsUnder(clean, domain))) continue;

            rule.UsedSeconds = rule.UsedToday().TotalSeconds + seconds;
            rule.UsedDay = today;
            changed = true;
        }
        if (changed) _store.SaveRules(rules);
    }

    /// <summary>A strict rule is "locked" while it is active, and also when it is about to be (within
    /// the hour before its schedule, or once its daily limit has started counting): otherwise
    /// deleting it one minute before would be enough.</summary>
    public static bool IsLocked(BlockRule rule) => rule.StrictMode && (IsActiveNow(rule) || IsActiveSoon(rule));

    private static bool IsActiveSoon(BlockRule rule)
    {
        if (!rule.Enabled) return false;
        if (Clock.UtcNow - rule.CreatedUtc < TimeSpan.FromMinutes(10)) return false; // time to fix a mistake
        if (rule.DailyLimitMinutes != null && rule.UsedToday() > TimeSpan.Zero) return true;
        return rule.Schedule?.IsActiveAt(Clock.Now.AddHours(1)) ?? false;
    }

    public static bool IsActiveNow(BlockRule rule)
    {
        if (!rule.Enabled) return false;

        if (IsInManualSession(rule) || rule.LimitReached()) return true;

        // Once a focus session has expired the rule goes back to its schedule (the expired
        // ManuallyActive flag must not hide the schedule forever).
        return rule.Schedule?.IsActiveAt(Clock.Now) ?? false;
    }

    /// <summary>Local time when the block in progress ends (null: no known end).</summary>
    public static DateTime? ActiveUntil(BlockRule rule)
    {
        var inSession = IsInManualSession(rule);
        if (inSession && rule.ManualSessionEndsUtc == null) return null; // open-ended session

        var now = Clock.Now;
        var sessionEnd = inSession ? rule.ManualSessionEndsUtc?.ToLocalTime() : null;
        var scheduled = rule.Schedule is { } s && s.IsActiveAt(now);
        if (scheduled && rule.Schedule!.IsAlways) return null; // a permanent rule has no end
        var scheduleEnd = scheduled ? ScheduleEnd(rule.Schedule!, now) : null;
        var limitEnd = rule.LimitReached() ? now.Date.AddDays(1) : (DateTime?)null;

        // They can overlap: the rule stays active until the latest (null when there is none).
        return new[] { sessionEnd, scheduleEnd, limitEnd }.Max();
    }

    private static DateTime? ScheduleEnd(Schedule s, DateTime now)
    {
        if (s.IsWholeDay)
        {
            // Runs until the first chosen day is over; every day, it never ends.
            if (s.IsAlways) return null;
            var end = now.Date.AddDays(1);
            while (s.Days.Contains(end.DayOfWeek)) end = end.AddDays(1);
            return end;
        }
        var todayEnd = now.Date + s.EndTime;
        if (s.StartTime <= s.EndTime) return todayEnd;
        // Overnight window: before midnight it ends tomorrow morning, after midnight today.
        return now.TimeOfDay >= s.StartTime ? todayEnd.AddDays(1) : todayEnd;
    }

    /// <summary>True while a manual "focus session" is running (no end time = until stopped).</summary>
    public static bool IsInManualSession(BlockRule rule)
    {
        if (!rule.Enabled || !rule.ManuallyActive) return false;
        return rule.ManualSessionEndsUtc == null || Clock.UtcNow < rule.ManualSessionEndsUtc;
    }
}
