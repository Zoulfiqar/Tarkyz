using System;

namespace Tarkyz.Core.Models;

/// <summary>Tracks a pending or completed emergency-unlock request for a given rule.</summary>
public class EmergencyUnlock
{
    public string RuleId { get; set; } = string.Empty;

    public DateTime RequestedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Time at which the code becomes visible/usable.</summary>
    public DateTime CodeAvailableUtc { get; set; }

    /// <summary>The release code, generated at request time but only revealed once CodeAvailableUtc passes.</summary>
    public string Code { get; set; } = string.Empty;

    public bool Consumed { get; set; }

    public DateTime? ConsumedUtc { get; set; }
}
