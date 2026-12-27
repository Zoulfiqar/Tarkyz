using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;

namespace Tarkyz.UI;

public enum PomodoroPhase { Idle, Focus, ShortBreak, LongBreak }

public sealed class PomodoroSettings
{
    public int Focus { get; set; } = 25;
    public int ShortBreak { get; set; } = 5;
    public int LongBreak { get; set; } = 15;
    /// <summary>Focus periods before a long break.</summary>
    public int Cycles { get; set; } = 4;
    public bool AutoBreak { get; set; } = true;
    public bool AutoFocus { get; set; }
    public bool Sound { get; set; } = true;
    public bool Notify { get; set; } = true;
    /// <summary>Rule switched on during each focus period; null = a plain timer.</summary>
    public string? RuleId { get; set; }
    /// <summary>Minutes of focus wanted each day; 0 = no goal.</summary>
    public int DailyGoal { get; set; }
}

/// <summary>
/// The Pomodoro timer: focus periods that switch a rule on, then breaks that lift it.
/// The blocking itself is an ordinary focus session asked of the service, so a strict rule
/// stays locked until the end of the current period even if the timer is stopped.
/// </summary>
public static class Pomodoro
{
    public static readonly (string Name, int Focus, int ShortBreak, int LongBreak, int Cycles)[] Presets =
    {
        ("classique", 25, 5, 15, 4),
        ("sprint", 15, 3, 10, 4),
        ("intense", 50, 10, 30, 3),
        ("marathon", 90, 20, 30, 2)
    };

    private sealed class Data
    {
        public PomodoroSettings Settings { get; set; } = new();
        public Dictionary<string, int> Done { get; set; } = new();
        /// <summary>Minutes of focus finished each day: the length can change from one focus to the next.</summary>
        public Dictionary<string, int> Minutes { get; set; } = new();
    }

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tarkyz", "pomodoro.json");

    private static readonly Data Saved = Load();
    private static readonly DispatcherTimer Timer = CreateTimer();
    private static DateTime _endsUtc;
    private static TimeSpan _remaining;
    /// <summary>Length of the period under way: changing the settings only counts from the next one.</summary>
    private static TimeSpan _length;

    public static PomodoroSettings Settings => Saved.Settings;
    public static PomodoroPhase Phase { get; private set; } = PomodoroPhase.Idle;
    public static bool Running { get; private set; }
    /// <summary>The focus period under way, from 1 to Settings.Cycles.</summary>
    public static int Cycle { get; private set; } = 1;

    /// <summary>Finds a rule by id among those shown; set by the main window.</summary>
    public static Func<string, BlockRule?> FindRule { get; set; } = _ => null;

    /// <summary>Phase, pause or settings changed.</summary>
    public static event Action? Changed;
    /// <summary>A session was started or ended on the service: the rules list is out of date.</summary>
    public static event Action? RulesTouched;
    /// <summary>A message worth a notification: title, text.</summary>
    public static event Action<string, string>? Announced;

    public static BlockRule? Rule => Settings.RuleId is { } id ? FindRule(id) : null;

    public static bool IsStrict => Rule is { StrictMode: true };

    /// <summary>A strict focus period cannot be paused: that would be a way around the lock.</summary>
    public static bool CanPause => Running && !(Phase == PomodoroPhase.Focus && IsStrict);

    public static int DoneToday => Saved.Done.GetValueOrDefault(Today);

    public static int DoneOn(DateTime day) =>
        Saved.Done.GetValueOrDefault(day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Minutes of focus done that day, the focus under way included
    /// (days saved before this was counted: a guess from the count).</summary>
    public static int MinutesOn(DateTime day) =>
        SavedMinutesOn(day) + (day.Date == DateTime.Today ? FocusMinutesSoFar : 0);

    private static int SavedMinutesOn(DateTime day)
    {
        var key = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return Saved.Minutes.TryGetValue(key, out var minutes) ? minutes : DoneOn(day) * Settings.Focus;
    }

    /// <summary>Whole minutes already spent in the focus period under way (paused or not).</summary>
    private static int FocusMinutesSoFar =>
        Phase == PomodoroPhase.Focus ? Math.Max(0, (int)(_length - Remaining).TotalMinutes) : 0;

    public static int MinutesToday => MinutesOn(DateTime.Today);

    public static bool GoalReached => Settings.DailyGoal > 0 && MinutesToday >= Settings.DailyGoal;

    /// <summary>« 45 min », « 2 h », « 2 h 30 ».</summary>
    public static string Duration(int minutes)
    {
        if (minutes < 60) return $"{minutes} min";
        var (h, m) = (minutes / 60, minutes % 60);
        return m == 0 ? $"{h} h" : Lang.Pick($"{h} h {m:00}", $"{h} h {m:00} min");
    }

    /// <summary>« 2 h 30 / 6 h », the progress toward today's goal.</summary>
    public static string GoalText => $"{Duration(MinutesToday)} / {Duration(Settings.DailyGoal)}";

    /// <summary>Focus periods finished over the last seven days: each one leaves something in the scene.</summary>
    public static int DoneThisWeek => Enumerable.Range(0, 7).Sum(d => DoneOn(DateTime.Today.AddDays(-d)));

    public static TimeSpan Remaining
    {
        get
        {
            var left = Running ? _endsUtc - DateTime.UtcNow : _remaining;
            return left < TimeSpan.Zero ? TimeSpan.Zero : left;
        }
    }

    public static double Progress => Phase == PomodoroPhase.Idle ? 0 : 1 - Remaining / _length;

    public static string PresetName =>
        Presets.FirstOrDefault(p => p.Focus == Settings.Focus && p.ShortBreak == Settings.ShortBreak
                                    && p.LongBreak == Settings.LongBreak && p.Cycles == Settings.Cycles).Name is { } name ? Lang.T(name) : Lang.T("perso");

    public static string PhaseName(PomodoroPhase phase) => phase switch
    {
        PomodoroPhase.Focus => $"focus {Cycle}/{Settings.Cycles}",
        PomodoroPhase.ShortBreak => Lang.T("pause"),
        PomodoroPhase.LongBreak => Lang.T("longue pause"),
        _ => string.Empty
    };

    // ---------- controls ----------

    public static void Start()
    {
        if (Running) return;
        if (Phase == PomodoroPhase.Idle)
        {
            Cycle = 1;
            Enter(PomodoroPhase.Focus, run: true);
        }
        else
        {
            Run();
        }
    }

    public static void Pause()
    {
        if (!CanPause) return;
        _remaining = Remaining;
        Running = false;
        if (Phase == PomodoroPhase.Focus) EndBlocking();
        Changed?.Invoke();
    }

    /// <summary>Goes straight to the next period, without counting the current one.</summary>
    public static void Skip()
    {
        if (Phase == PomodoroPhase.Idle) return;
        if (Phase == PomodoroPhase.Focus)
        {
            EndBlocking();
            Bank(FocusMinutesSoFar, finished: false); // the minutes worked still count toward the goal
        }
        Enter(Next(), run: true);
    }

    public static void Stop()
    {
        if (Phase == PomodoroPhase.Idle) return;
        var wasFocus = Phase == PomodoroPhase.Focus;
        if (wasFocus) Bank(FocusMinutesSoFar, finished: false);
        Phase = PomodoroPhase.Idle;
        Running = false;
        if (wasFocus) EndBlocking();
        Changed?.Invoke();
    }

    /// <summary>Adds focus minutes to today, and cheers the first time the daily goal is reached.</summary>
    private static void Bank(int minutes, bool finished)
    {
        if (minutes <= 0 && !finished) return;
        var before = SavedMinutesOn(DateTime.Today);
        Saved.Minutes[Today] = before + minutes;
        if (finished) Saved.Done[Today] = DoneToday + 1;
        Save();
        var goal = Settings.DailyGoal;
        if (goal > 0 && before < goal && before + minutes >= goal && Settings.Notify)
            Announced?.Invoke(Lang.T("Objectif du jour atteint"),
                Lang.Pick($"{Duration(before + minutes)} de focus aujourd'hui. Bravo, belle journée de travail.",
                    $"{Duration(before + minutes)} of focus today. Well done, that was a good day's work."));
    }

    public static void UsePreset(int index)
    {
        var p = Presets[index];
        Settings.Focus = p.Focus;
        Settings.ShortBreak = p.ShortBreak;
        Settings.LongBreak = p.LongBreak;
        Settings.Cycles = p.Cycles;
        SaveSettings();
    }

    public static void SaveSettings()
    {
        Save();
        Changed?.Invoke();
    }

    // ---------- engine ----------

    private static DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => Tick();
        timer.Start();
        return timer;
    }

    private static void Tick()
    {
        if (!Running || DateTime.UtcNow < _endsUtc) return;

        // Long past the end: the PC was asleep. Nothing to count, and nothing starts by itself.
        var slept = DateTime.UtcNow - _endsUtc > TimeSpan.FromMinutes(2);
        var ended = Phase;
        if (ended == PomodoroPhase.Focus)
        {
            EndBlocking();
            if (!slept) Bank((int)Math.Round(_length.TotalMinutes), finished: true);
        }

        var next = Next();
        var run = !slept && (next == PomodoroPhase.Focus ? Settings.AutoFocus : Settings.AutoBreak);
        Enter(next, run);

        if (Settings.Sound) Sounds.Ring(ended == PomodoroPhase.Focus ? Tarkyz.Core.Sound.Chime.FocusDone : Tarkyz.Core.Sound.Chime.BreakDone);
        if (Settings.Notify)
        {
            Announced?.Invoke(
                Lang.T(ended == PomodoroPhase.Focus ? "Focus terminé, bravo" : "La pause est finie"),
                Lang.Pick($"{(run ? "C'est parti" : "Prêt")} : {PhaseName(next)}, {(int)Length(next).TotalMinutes} min.",
                    $"{(run ? "Here we go" : "Ready")}: {PhaseName(next)}, {(int)Length(next).TotalMinutes} min.")
                + (run ? string.Empty : Lang.T(" Clique sur reprendre dans Tarkyz.")));
        }
    }

    private static PomodoroPhase Next()
    {
        switch (Phase)
        {
            case PomodoroPhase.Focus:
                return Cycle >= Settings.Cycles ? PomodoroPhase.LongBreak : PomodoroPhase.ShortBreak;
            case PomodoroPhase.LongBreak:
                Cycle = 1;
                return PomodoroPhase.Focus;
            default:
                Cycle++;
                return PomodoroPhase.Focus;
        }
    }

    private static void Enter(PomodoroPhase phase, bool run)
    {
        Phase = phase;
        Running = false;
        _remaining = _length = Length(phase);
        if (run) Run();
        else Changed?.Invoke();
    }

    private static void Run()
    {
        _endsUtc = DateTime.UtcNow + _remaining;
        Running = true;
        if (Phase == PomodoroPhase.Focus) StartBlocking();
        Changed?.Invoke();
    }

    private static TimeSpan Length(PomodoroPhase phase) => TimeSpan.FromMinutes(phase switch
    {
        PomodoroPhase.ShortBreak => Settings.ShortBreak,
        PomodoroPhase.LongBreak => Settings.LongBreak,
        _ => Settings.Focus
    });

    // ---------- blocking ----------

    private static string? _blockedRuleId;

    private static void StartBlocking()
    {
        if (Rule is not { Enabled: true } rule) return;
        _blockedRuleId = rule.Id;
        _ = AskService(new IpcMessage
        {
            Command = IpcCommand.StartManualSession,
            RuleId = rule.Id,
            DurationMinutes = Math.Max(1, (int)Math.Ceiling(Remaining.TotalMinutes))
        }, failure: Lang.T("Le blocage n'a pas pu démarrer : le service Tarkyz ne répond pas."));
    }

    /// <summary>The service refuses this for a locked strict rule, which then ends on its own.</summary>
    private static void EndBlocking()
    {
        if (_blockedRuleId == null) return;
        _ = AskService(new IpcMessage { Command = IpcCommand.StopManualSession, RuleId = _blockedRuleId }, failure: null);
        _blockedRuleId = null;
    }

    private static async Task AskService(IpcMessage message, string? failure)
    {
        IpcMessage? response = null;
        try
        {
            response = await App.ServiceClient.SendAsync(message);
        }
        catch
        {
            // Service unreachable: handled below.
        }
        if (response is not { Success: true } && failure != null) Announced?.Invoke("Tarkyz", failure);
        RulesTouched?.Invoke();
    }

    // ---------- handing over to a restarted app (language switch) ----------

    private sealed class Handover
    {
        public PomodoroPhase Phase { get; set; }
        public bool Running { get; set; }
        public int Cycle { get; set; }
        public DateTime EndsUtc { get; set; }
        public TimeSpan Remaining { get; set; }
        public TimeSpan Length { get; set; }
        public string? BlockedRuleId { get; set; }
        public DateTime WrittenUtc { get; set; }
    }

    private static readonly string HandoverPath = Path.Combine(Path.GetDirectoryName(FilePath)!, "pomodoro-relance.json");

    /// <summary>Written just before the app restarts itself, so the period under way goes on.</summary>
    public static void SaveForRestart()
    {
        if (Phase == PomodoroPhase.Idle) return;
        try
        {
            File.WriteAllText(HandoverPath, JsonSerializer.Serialize(new Handover
            {
                Phase = Phase, Running = Running, Cycle = Cycle, EndsUtc = _endsUtc, Remaining = _remaining, Length = _length,
                BlockedRuleId = _blockedRuleId, WrittenUtc = DateTime.UtcNow
            }));
        }
        catch
        {
            // The period is lost, as before.
        }
    }

    /// <summary>Picks up the period the previous app handed over. The service already blocks: nothing is asked of it.</summary>
    public static void ResumeAfterRestart()
    {
        try
        {
            if (!File.Exists(HandoverPath)) return;
            var handover = JsonSerializer.Deserialize<Handover>(File.ReadAllText(HandoverPath));
            File.Delete(HandoverPath);
            if (handover == null || handover.Phase == PomodoroPhase.Idle
                || DateTime.UtcNow - handover.WrittenUtc > TimeSpan.FromMinutes(1)) return;
            Phase = handover.Phase;
            Running = handover.Running;
            Cycle = Math.Clamp(handover.Cycle, 1, Settings.Cycles);
            _endsUtc = handover.EndsUtc;
            _remaining = handover.Remaining;
            _length = handover.Length > TimeSpan.Zero ? handover.Length : Length(Phase);
            _blockedRuleId = handover.BlockedRuleId;
            Changed?.Invoke();
        }
        catch
        {
            // Nothing to pick up.
        }
    }

    public static void ForgetRestart()
    {
        try { File.Delete(HandoverPath); } catch { }
    }

    // ---------- storage ----------

    private static string Today => DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static Data Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath)) is { } data)
            {
                var s = data.Settings;
                s.Focus = Math.Clamp(s.Focus, 1, 240);
                s.ShortBreak = Math.Clamp(s.ShortBreak, 1, 120);
                s.LongBreak = Math.Clamp(s.LongBreak, 1, 240);
                s.Cycles = Math.Clamp(s.Cycles, 1, 12);
                return data;
            }
        }
        catch
        {
            // Unreadable file: back to the defaults.
        }
        return new Data();
    }

    private static void Save()
    {
        try
        {
            foreach (var old in Saved.Done.Keys.OrderByDescending(d => d, StringComparer.Ordinal).Skip(60).ToList())
            {
                Saved.Done.Remove(old);
                Saved.Minutes.Remove(old);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Saved));
        }
        catch
        {
            // Not saved: only the settings and the counter would be lost.
        }
    }
}
