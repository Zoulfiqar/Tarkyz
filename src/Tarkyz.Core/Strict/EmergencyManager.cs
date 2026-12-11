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

        var alreadyPending = history.FirstOrDefault(h => IsPending(h, ruleId));
        if (alreadyPending != null)
        {
            created = alreadyPending;
            return EmergencyRequestResult.AlreadyPending;
        }

        var usesToday = history.Count(h =>
            h.RuleId == ruleId && h.Consumed && h.ConsumedUtc > Clock.UtcNow.AddHours(-24));
        if (usesToday >= settings.MaxUsesPerDay)
            return EmergencyRequestResult.DailyLimitReached;

        var unlock = new EmergencyUnlock
        {
            RuleId = ruleId,
            RequestedUtc = Clock.UtcNow,
            CodeAvailableUtc = Clock.UtcNow.Add(settings.WaitBeforeCodeReveal),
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
        return history.FirstOrDefault(h => IsPending(h, ruleId));
    }

    public EmergencyConfirmResult ConfirmUnlock(string ruleId, string enteredCode)
    {
        var history = _store.LoadEmergencyHistory();
        var pending = history.FirstOrDefault(h => IsPending(h, ruleId));

        if (pending == null) return EmergencyConfirmResult.NoPendingRequest;
        if (pending.Consumed) return EmergencyConfirmResult.AlreadyConsumed;
        if (Clock.UtcNow < pending.CodeAvailableUtc) return EmergencyConfirmResult.NotReady;

        if (!string.Equals(pending.Code, enteredCode.Trim(), StringComparison.OrdinalIgnoreCase))
            return EmergencyConfirmResult.WrongCode;

        pending.Consumed = true;
        pending.ConsumedUtc = Clock.UtcNow;
        _store.SaveEmergencyHistory(history);

        return EmergencyConfirmResult.Success;
    }

    /// <summary>The code can be used for an hour: asking today "just in case" must not open the rule tomorrow.</summary>
    private static bool IsPending(EmergencyUnlock unlock, string ruleId) =>
        unlock.RuleId == ruleId && !unlock.Consumed && unlock.CodeAvailableUtc.AddHours(1) > Clock.UtcNow;

    private static string GenerateCode()
    {
        // 6-digit numeric code, cryptographically random.
        var bytes = RandomNumberGenerator.GetBytes(4);
        var value = BitConverter.ToUInt32(bytes, 0) % 1_000_000;
        return value.ToString("D6");
    }
}
