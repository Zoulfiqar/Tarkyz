using System;
using System.Collections.Generic;
using System.Linq;
using Tarkyz.Core.Ipc;

namespace Tarkyz.Core.Blocking;

/// <summary>
/// The decisions of <see cref="ProcessWatcher"/>, without any real process: which open apps get
/// their warning delay, which ones must be closed now, and which new launches are killed at once.
/// Times are milliseconds on a steady clock (Environment.TickCount64 in the service).
/// </summary>
internal sealed class ClosingTimers
{
    private readonly object _lock = new();
    private readonly long _delayMs;
    private HashSet<string> _blocked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Open apps that will be closed, with the time it happens.</summary>
    private readonly Dictionary<string, long> _closingAt = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Apps closed after their warning, and when. Opened again soon after (a browser
    /// relaunched during an allowlist, say), they are not warned twice: that would give a free
    /// minute at every relaunch.</summary>
    private readonly Dictionary<string, long> _closedAt = new(StringComparer.OrdinalIgnoreCase);
    private const long RememberMs = 10 * 60_000;

    public ClosingTimers(TimeSpan warningDelay)
    {
        _delayMs = (long)warningDelay.TotalMilliseconds;
    }

    /// <summary>One service tick.</summary>
    /// <param name="blocked">The apps blocked from now on (already cleaned).</param>
    /// <param name="running">The blocked apps found open (any number of processes each).</param>
    /// <returns>The apps that just got their warning, and the apps to close now.</returns>
    public (List<string> NewlyClosing, HashSet<string> Kill) Tick(
        HashSet<string> blocked, IEnumerable<string> running, long now)
    {
        var runningNames = running.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var newlyClosing = new List<string>();
        var kill = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        lock (_lock)
        {
            // Forget apps that were closed meanwhile or are no longer blocked.
            foreach (var name in _closingAt.Keys.Where(n => !runningNames.Contains(n)).ToList())
                _closingAt.Remove(name);

            foreach (var old in _closedAt.Where(c => now - c.Value >= RememberMs).Select(c => c.Key).ToList())
                _closedAt.Remove(old);

            foreach (var exe in runningNames)
            {
                // Open when it became blocked: it gets the warning delay first, unless it already had it lately.
                if (!_blocked.Contains(exe) && !_closedAt.ContainsKey(exe) && _closingAt.TryAdd(exe, now + _delayMs))
                    newlyClosing.Add(exe);

                if (!_closingAt.TryGetValue(exe, out var deadline) || deadline <= now)
                    kill.Add(exe);
            }

            foreach (var exe in kill)
            {
                // Only an app that had its warning is remembered; one closed at launch never had any.
                if (_closingAt.Remove(exe)) _closedAt[exe] = now;
            }
            _blocked = blocked;
        }

        return (newlyClosing, kill);
    }

    /// <summary>A launch seen by WMI. During the warning delay, the app may still start helper
    /// processes of its own (browsers do it all the time): it is left alone until the end.</summary>
    public bool KillsOnLaunch(string exe)
    {
        lock (_lock)
        {
            return _blocked.Contains(exe) && !_closingAt.ContainsKey(exe);
        }
    }

    /// <summary>Apps currently in their warning delay, for the UI to announce.</summary>
    public List<AppClosing> Closing(long now)
    {
        lock (_lock)
        {
            return _closingAt
                .Select(c => new AppClosing
                {
                    Exe = c.Key,
                    SecondsLeft = (int)Math.Max(0, Math.Ceiling((c.Value - now) / 1000.0))
                })
                .ToList();
        }
    }
}
