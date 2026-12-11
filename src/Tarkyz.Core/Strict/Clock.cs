using System;

namespace Tarkyz.Core.Strict;

/// <summary>
/// The time the rules go by. In the service it follows the system clock, except while a strict
/// rule is locked: then it runs on its own, so that changing the Windows clock or time zone
/// does not end the block. In the UI (not guarded) it is simply the system clock.
/// </summary>
public static class Clock
{
    /// <summary>Small corrections (time synchronisation) are always accepted.</summary>
    private static readonly TimeSpan SmallCorrection = TimeSpan.FromSeconds(3);

    private static readonly object Lock = new();
    private static bool _guarded;
    private static DateTime _baseUtc;
    private static long _baseTick;

    public static DateTime UtcNow
    {
        get
        {
            lock (Lock)
            {
                // The tick count goes on during sleep and hibernation.
                return _guarded ? _baseUtc.AddMilliseconds(Environment.TickCount64 - _baseTick) : DateTime.UtcNow;
            }
        }
    }

    public static DateTime Now => UtcNow.ToLocalTime();

    /// <summary>Called on every service tick. Returns false when a clock change is being ignored.</summary>
    public static bool Guard(bool locked)
    {
        var system = DateTime.UtcNow;
        if (_guarded && locked && (system - UtcNow).Duration() > SmallCorrection) return false;

        lock (Lock)
        {
            _guarded = true;
            _baseUtc = system;
            _baseTick = Environment.TickCount64;
        }
        if (!locked) TimeZoneInfo.ClearCachedData(); // follow the user who travels
        return true;
    }
}
