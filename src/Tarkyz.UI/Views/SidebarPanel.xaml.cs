using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Models;
using Tarkyz.UI.Controls;
using Tarkyz.UI.ViewModels;

namespace Tarkyz.UI.Views;

/// <summary>The sidebar's panels: what is blocked now, quick focus, the week, and totals.</summary>
public partial class SidebarPanel : UserControl
{
    private static readonly (DayOfWeek Day, string Letter, string Name)[] Week =
    {
        (DayOfWeek.Monday, Lang.Pick("L", "M"), Lang.T("lundi")), (DayOfWeek.Tuesday, Lang.Pick("M", "T"), Lang.T("mardi")),
        (DayOfWeek.Wednesday, Lang.Pick("M", "W"), Lang.T("mercredi")), (DayOfWeek.Thursday, Lang.Pick("J", "T"), Lang.T("jeudi")),
        (DayOfWeek.Friday, Lang.Pick("V", "F"), Lang.T("vendredi")), (DayOfWeek.Saturday, "S", Lang.T("samedi")),
        (DayOfWeek.Sunday, Lang.Pick("D", "S"), Lang.T("dimanche"))
    };

    private IReadOnlyList<RuleCardViewModel> _rules = Array.Empty<RuleCardViewModel>();
    private DayOfWeek _shownDay;

    /// <summary>The user pressed start (or resume): the window confirms first if the rule is strict.</summary>
    public event Action? PomodoroStartRequested;

    public event Action? PomodoroOptionsRequested;

    public event Action? WeekRequested;

    public event Action? GoalRequested;

    public event Action? FullScreenRequested;

    public SidebarPanel()
    {
        InitializeComponent();
        Lang.Translate(this);
        Pomodoro.Changed += ShowPomodoro;
        Profile.Changed += ShowScreenTime;
        Profile.Changed += ShowSeries;
        DaysHeld.Changed += ShowSeries;
        ScreenTime.MinutePassed += () => { if (IsVisible) ShowSeries(); };
        ScreenTime.MinutePassed += () => { if (IsVisible) ShowGoal(); };
        Profile.Changed += ShowGoal;
        Pomodoro.Changed += ShowGoal;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        var shownMinutes = -1;
        timer.Tick += (_, _) =>
        {
            ShowNow();
            if (DateTime.Now.DayOfWeek != _shownDay) ShowWeek();
            // The daily goal moves minute by minute during a focus.
            if (Pomodoro.Settings.DailyGoal > 0 && Pomodoro.MinutesToday != shownMinutes)
            {
                shownMinutes = Pomodoro.MinutesToday;
                ShowPomodoro();
            }
        };
        IsVisibleChanged += (_, _) =>
        {
            timer.IsEnabled = IsVisible;
            if (IsVisible) SetRules(_rules);
        };
    }

    public void SetRules(IReadOnlyList<RuleCardViewModel> rules)
    {
        _rules = rules;
        ShowPomodoro();
        ShowWeek();
        ShowGoal();

        var enabled = _rules.Where(r => r.Rule.Enabled).Select(r => r.Rule).ToList();
        var apps = enabled.SelectMany(r => r.BlockedApps).Select(a => Path.GetFileName(a))
            .Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var sites = enabled.SelectMany(r => r.BlockAdult ? r.BlockedDomains.Concat(AdultSites.Domains) : r.BlockedDomains).Distinct().Count();
        WatchText.Text = Lang.Pick($"■ {apps} appli{(apps > 1 ? "s" : "")} et {sites} site{(sites > 1 ? "s" : "")} dans tes règles",
            $"■ {apps} app{(apps != 1 ? "s" : "")} and {sites} site{(sites != 1 ? "s" : "")} in your rules");
        ShowScreenTime();
    }

    // ---------- screen time ----------

    private void ShowScreenTime()
    {
        var total = ScreenTime.TotalOn(DateTime.Today);
        ScreenTotalText.Text = Duration(total);

        var yesterday = DateTime.Today.AddDays(-1);
        ScreenCompareText.Text = ScreenTime.HasDataOn(yesterday)
            ? Lang.Pick($"aujourd'hui · hier : {Duration(ScreenTime.TotalOn(yesterday))}", $"today · yesterday: {Duration(ScreenTime.TotalOn(yesterday))}")
            : Lang.T("aujourd'hui");

        var target = Profile.Current.TargetHours;
        ScreenGoalText.Visibility = target > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (target > 0)
        {
            var over = total - TimeSpan.FromHours(target);
            ScreenGoalText.Text = over.TotalMinutes >= 1
                ? Lang.Pick($"limite de {target:0} h dépassée de {Duration(over)}", $"{target:0} h limit passed by {Duration(over)}")
                : AsciiFx.ProgressBar(total.TotalHours / target, 14) + Lang.Pick($" sur {target:0} h", $" of {target:0} h");
            ScreenGoalText.TextWrapping = TextWrapping.Wrap;
        }

        var top = ScreenTime.TopApps(DateTime.Today, 3).Where(a => a.Time.TotalMinutes >= 1).ToList();
        ScreenAppsText.Visibility = top.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (top.Count == 0) return;

        var longest = top[0].Time.TotalSeconds;
        ScreenAppsText.Text = string.Join("\n", top.Select(a =>
        {
            var name = a.App.Length > 11 ? a.App[..10] + "…" : a.App;
            var cells = Math.Max(1, (int)Math.Round(6 * a.Time.TotalSeconds / longest));
            return name.PadRight(11) + " " + (new string('#', cells) + new string('·', 6 - cells)) + " " + Duration(a.Time).PadLeft(7);
        }));
    }

    private void OnWeekClick(object sender, RoutedEventArgs e) => WeekRequested?.Invoke();

    private static string Duration(TimeSpan t) =>
        t.TotalMinutes < 1 ? "0 min"
        : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min"
        : $"{(int)t.TotalHours} h {t.Minutes:00}";

    private void ShowNow()
    {
        if (Pomodoro.Phase != PomodoroPhase.Idle)
        {
            var remaining = Pomodoro.Remaining;
            ClockText.Text = $"{(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}";
            StateText.Text = Pomodoro.PhaseName(Pomodoro.Phase) + (Pomodoro.Running ? string.Empty : Lang.T(" · en attente"));
            BarText.Visibility = Visibility.Visible;
            BarText.Text = AsciiFx.ProgressBar(Pomodoro.Progress, 20);
            return;
        }

        var active = _rules.Where(r => r.IsActiveNow).ToList();
        // The block that lasts longest tells when things are free again.
        var main = active.OrderByDescending(r => Tarkyz.Core.Strict.RuleEngine.ActiveUntil(r.Rule) ?? DateTime.MaxValue).FirstOrDefault();

        if (main == null)
        {
            ClockText.Text = DateTime.Now.ToString("HH:mm");
            StateText.Text = Lang.T("aucun blocage en cours");
            BarText.Visibility = Visibility.Collapsed;
            return;
        }

        var others = active.Count > 1 ? $" +{active.Count - 1}" : string.Empty;
        StateText.Text = (main.IsLocked ? "[■] " : "(●) ") + main.Name + others;

        if (Tarkyz.Core.Strict.RuleEngine.ActiveUntil(main.Rule) is { } end)
        {
            var left = end - DateTime.Now;
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            ClockText.Text = left.TotalHours >= 1
                ? $"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}"
                : $"{left.Minutes:00}:{left.Seconds:00}";
        }
        else
        {
            ClockText.Text = DateTime.Now.ToString("HH:mm");
        }

        BarText.Visibility = main.InFocusSession ? Visibility.Visible : Visibility.Collapsed;
        if (main.InFocusSession) BarText.Text = AsciiFx.ProgressBar(main.FocusProgress, 20);
    }

    // ---------- pomodoro ----------

    private void ShowPomodoro()
    {
        var s = Pomodoro.Settings;
        var idle = Pomodoro.Phase == PomodoroPhase.Idle;

        RhythmButton.Content = $"{Pomodoro.PresetName} {s.Focus}/{s.ShortBreak}" + (idle ? "  ▸" : string.Empty);
        RhythmButton.IsHitTestVisible = idle; // the rhythm does not change mid-way
        PomodoroRuleText.Text = Pomodoro.Rule is { } rule
            ? Lang.T("bloque : ") + (rule.StrictMode ? "[■] " : string.Empty) + rule.Name
            : Lang.T("sans blocage (voir options)");

        PlayButton.Content = Lang.T(Pomodoro.Running ? "pause" : idle ? "> démarrer" : "reprendre");
        PlayButton.IsEnabled = !Pomodoro.Running || Pomodoro.CanPause;
        SkipButton.Visibility = StopButton.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
        OptionsButton.Visibility = idle ? Visibility.Visible : Visibility.Collapsed;

        var done = Pomodoro.DoneToday;
        DoneText.Text = done == 0 ? Lang.T("○ aucun aujourd'hui") : new string('●', Math.Min(done, 12)) + Lang.Pick($" {done} aujourd'hui", $" {done} today");
        if (s.DailyGoal > 0)
            DoneText.Text += "\n" + AsciiFx.ProgressBar(Math.Min(1, Pomodoro.MinutesToday / (double)s.DailyGoal), 12)
                             + " " + Pomodoro.GoalText + (Pomodoro.GoalReached ? " ★" : string.Empty);

        // Each focus finished this week leaves something in the scene, depending on the theme.
        var week = Pomodoro.DoneThisWeek;
        var (fr, en) = ThemeManager.Scene switch
        {
            Controls.SceneKind.Water => ("un canard sur l'eau", "a duck on the water"),
            Controls.SceneKind.Clouds => ("un oiseau dans le ciel", "a bird in the sky"),
            Controls.SceneKind.Stars => ("une étoile dorée", "a golden star"),
            _ => ("une grande fleur dans le pré", "a tall flower in the meadow")
        };
        DoneText.ToolTip = Lang.Pick(
            $"Chaque focus terminé laisse {fr} dans le décor. Cette semaine : {week}.",
            $"Each finished focus leaves {en} in the scene. This week: {week}.");
        ShowNow();
    }

    // ---------- positive goal ----------

    private bool _goalCheered;

    private void ShowGoal()
    {
        var profile = Profile.Current;
        if (!profile.HasGoal)
        {
            GoalText.Text = Lang.T("Du temps pour ce qui compte ?");
            GoalBar.Visibility = Visibility.Collapsed;
            GoalNote.Text = Lang.T("Lecture, code, révisions… choisis un objectif positif.");
            GoalButton.Content = Lang.T("choisir un objectif");
            return;
        }

        var done = (int)profile.GoalDoneOn(DateTime.Today).TotalMinutes;
        var target = profile.GoalMinutes;
        GoalText.Text = $"★ {profile.GoalName}";
        GoalBar.Visibility = Visibility.Visible;
        GoalBar.Text = AsciiFx.ProgressBar(Math.Min(1, done / (double)target), 16) + $" {done}/{target} min";
        GoalButton.Content = Lang.T("modifier");
        if (done >= target)
        {
            GoalNote.Text = Lang.T("Objectif atteint aujourd'hui, bravo ! 🌻");
            if (!_goalCheered) GoalReached?.Invoke();
            _goalCheered = true;
        }
        else
        {
            GoalNote.Text = done == 0 ? Lang.T("Pas encore commencé aujourd'hui.")
                : Lang.Pick($"Encore {target - done} min aujourd'hui.", $"{target - done} more min today.");
            _goalCheered = false;
        }
    }

    /// <summary>The goal was just reached: the window can celebrate.</summary>
    public event Action? GoalReached;

    private void OnFullScreenClick(object sender, RoutedEventArgs e) => FullScreenRequested?.Invoke();

    private void OnGoalClick(object sender, RoutedEventArgs e) => GoalRequested?.Invoke();

    private void OnNextRhythmClick(object sender, RoutedEventArgs e)
    {
        var index = Array.FindIndex(Pomodoro.Presets, p => Lang.T(p.Name) == Pomodoro.PresetName);
        Pomodoro.UsePreset((index + 1) % Pomodoro.Presets.Length);
    }

    private void OnPlayClick(object sender, RoutedEventArgs e)
    {
        if (Pomodoro.Running) Pomodoro.Pause();
        else PomodoroStartRequested?.Invoke();
    }

    private void OnSkipClick(object sender, RoutedEventArgs e) => Pomodoro.Skip();

    private void OnStopClick(object sender, RoutedEventArgs e) => Pomodoro.Stop();

    private void OnOptionsClick(object sender, RoutedEventArgs e) => PomodoroOptionsRequested?.Invoke();

    // ---------- days held ----------

    private void ShowSeries()
    {
        var days = DaysHeld.Current;
        var record = DaysHeld.Record;
        SeriesText.Text = days == 0 ? Lang.T("✿ 0 jour tenu")
            : Lang.Pick($"✿ {days} jour{(days > 1 ? "s" : "")} tenu{(days > 1 ? "s" : "")}", $"✿ {days} day{(days > 1 ? "s" : "")} held");

        SeriesNote.Text = DaysHeld.BrokenToday ? Lang.T("Aujourd'hui ne compte pas. Demain, ça repart.")
            : days == 0 ? Lang.T("Tiens bon aujourd'hui : demain, c'est le premier.")
            : record > days ? Lang.Pick($"record : {record} jours", $"record: {record} days")
            : days > 1 ? Lang.T("ton record, continue !")
            : Lang.T("c'est parti !");
    }

    // ---------- week ----------

    private void ShowWeek()
    {
        ShowSeries();
        var now = DateTime.Now;
        _shownDay = now.DayOfWeek;
        var planned = _rules.Where(r => r.Rule is { Enabled: true, Schedule.Days.Count: > 0 }).ToList();

        WeekGrid.Children.Clear();
        foreach (var (day, letter, name) in Week)
        {
            var count = planned.Count(r => r.Rule.Schedule!.Days.Contains(day));
            var cell = new TextBlock
            {
                Text = letter + "\n" + (count > 0 ? "■" : "·"),
                TextAlignment = TextAlignment.Center,
                ToolTip = count == 0 ? Lang.Pick($"{name} : rien de prévu", $"{name}: nothing planned")
                    : Lang.Pick($"{name} : {count} blocage{(count > 1 ? "s" : "")} prévu{(count > 1 ? "s" : "")}", $"{name}: {count} block{(count > 1 ? "s" : "")} planned")
            };
            cell.SetResourceReference(StyleProperty, "Text.Label");
            cell.SetResourceReference(TextBlock.ForegroundProperty,
                day == now.DayOfWeek ? "Sun" : count > 0 ? "OnForest" : "OnForestMuted");
            WeekGrid.Children.Add(cell);
        }

        var next = planned
            .SelectMany(r => Enumerable.Range(0, 8)
                .Select(d => now.Date.AddDays(d))
                .Where(date => r.Rule.Schedule!.Days.Contains(date.DayOfWeek))
                .Select(date => (r.Name, Start: date + r.Rule.Schedule!.StartTime)))
            .Where(x => x.Start > now)
            .OrderBy(x => x.Start)
            .FirstOrDefault();

        if (next.Name == null)
        {
            NextText.Text = Lang.T("Aucun blocage planifié.");
            return;
        }
        var days = (next.Start.Date - now.Date).Days;
        var when = days == 0 ? Lang.T("aujourd'hui") : days == 1 ? Lang.T("demain") : Week.First(w => w.Day == next.Start.DayOfWeek).Name;
        NextText.Text = Lang.Pick($"À venir : {next.Name}, {when} à {next.Start:HH\\:mm}", $"Coming up: {next.Name}, {when} at {next.Start:HH\\:mm}");
    }
}
