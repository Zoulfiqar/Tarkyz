using System;
using System.Linq;
using System.Security.Cryptography;
using Tarkyz.Core.Models;
using Tarkyz.Core.Storage;

namespace Tarkyz.Core.Strict;

public enum EmergencyRequestResult
{
    Started,
    AlreadyPending,
    DailyLimitReached
}

public enum EmergencyConfirmResult
{
    Success,
    NotReady,
    WrongCode,
    NoPendingRequest,
    AlreadyConsumed
}

/// <summary>
/// Implements the friction-based "break glass" flow for Strict Mode rules: request,
/// wait, reveal a code, confirm. This is deliberately slow and rate-limited by design -
/// it exists so a determined-but-impulsive moment doesn't undo a rule, not to create an
/// unbreakable lock on your own PC.
/// </summary>
public class EmergencyManager
{
    private readonly RuleStore _store;

    public EmergencyManager(RuleStore store)
    {
        _store = store;
    }

    public EmergencyRequestResult RequestUnlock(string ruleId, EmergencySettings settings, out EmergencyUnlock? created)
    {
        var history = _store.LoadEmergencyHistory();

        created = null;

        var alreadyPending = history.FirstOrDefault(h =>
            h.RuleId == ruleId && !h.Consumed && h.CodeAvailableUtc.AddHours(1) > DateTime.UtcNow);
        if (alreadyPending != null)
        {
            created = alreadyPending;
            return EmergencyRequestResult.AlreadyPending;
        }

        var usesToday = history.Count(h =>
            h.RuleId == ruleId && h.Consumed && h.ConsumedUtc > DateTime.UtcNow.AddHours(-24));
        if (usesToday >= settings.MaxUsesPerDay)
            return EmergencyRequestResult.DailyLimitReached;

        var unlock = new EmergencyUnlock
        {
            RuleId = ruleId,
            RequestedUtc = DateTime.UtcNow,
            CodeAvailableUtc = DateTime.UtcNow.Add(settings.WaitBeforeCodeReveal),
            Code = GenerateCode()
        };

        history.Add(unlock);
        _store.SaveEmergencyHistory(history);

        created = unlock;
        return EmergencyRequestResult.Started;
    }

    /// <summary>Returns the pending unlock for a rule, if any, regardless of whether the
    /// code is revealable yet. The UI uses this to show the countdown.</summary>
    public EmergencyUnlock? GetPending(string ruleId)
    {
        var history = _store.LoadEmergencyHistory();
        return history.FirstOrDefault(h => h.RuleId == ruleId && !h.Consumed);
    }

    public EmergencyConfirmResult ConfirmUnlock(string ruleId, string enteredCode)
    {
        var history = _store.LoadEmergencyHistory();
        var pending = history.FirstOrDefault(h => h.RuleId == ruleId && !h.Consumed);

        if (pending == null) return EmergencyConfirmResult.NoPendingRequest;
        if (pending.Consumed) return EmergencyConfirmResult.AlreadyConsumed;
        if (DateTime.UtcNow < pending.CodeAvailableUtc) return EmergencyConfirmResult.NotReady;

        if (!string.Equals(pending.Code, enteredCode.Trim(), StringComparison.OrdinalIgnoreCase))
            return EmergencyConfirmResult.WrongCode;

        pending.Consumed = true;
        pending.ConsumedUtc = DateTime.UtcNow;
        _store.SaveEmergencyHistory(history);

        return EmergencyConfirmResult.Success;
    }

    private static string GenerateCode()
    {
        // 6-digit numeric code, cryptographically random.
        var bytes = RandomNumberGenerator.GetBytes(4);
        var value = BitConverter.ToUInt32(bytes, 0) % 1_000_000;
        return value.ToString("D6");
    }
}
