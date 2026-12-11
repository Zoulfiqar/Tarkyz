using System;

namespace Tarkyz.Core.Models;

/// <summary>Global settings for the Emergency flow (used to release a Strict Mode rule early).</summary>
public class EmergencySettings
{
    /// <summary>How long the user must wait after requesting an emergency unlock
    /// before the release code is revealed.</summary>
    public TimeSpan WaitBeforeCodeReveal { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Maximum number of emergency unlocks allowed in a rolling 24h window.</summary>
    public int MaxUsesPerDay { get; set; } = 1;
}

public class AppSettings
{
    public EmergencySettings Emergency { get; set; } = new();

    /// <summary>Named pipe name used for UI <-> Service IPC.</summary>
    public string PipeName { get; set; } = "TarkyzServicePipe";
}
