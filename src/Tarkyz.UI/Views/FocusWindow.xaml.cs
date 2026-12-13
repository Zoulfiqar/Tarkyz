using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Tarkyz.UI.Controls;

namespace Tarkyz.UI.Views;

/// <summary>
/// Full screen, nothing but the time: the Pomodoro under way (or the block in progress) over the
/// calm living scene. Escape or F, or the button that shows when the mouse moves, leaves it; Space
/// starts or pauses, as in the main window (caught before the buttons, which would take it). Leaving
/// never stops a block: that stays the job of the rules.
/// </summary>
public partial class FocusWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Func<(string Name, DateTime? End)?> _block;
    private long _lastMove;

    /// <summary>The user pressed start: the main window confirms first if the rule is strict.</summary>
    public event Action? StartRequested;

    public FocusWindow(Func<(string Name, DateTime? End)?> block, double growth, int flowers, int rewards)
    {
        InitializeComponent();
        Lang.Translate(this);
        _block = block;
        Scene.Calm = 0.85;
        Scene.Growth = growth;
        Scene.Flowers = flowers;
        Scene.Rewards = rewards;

        _timer.Tick += (_, _) => Refresh();
        Pomodoro.Changed += Refresh;
        Closed += (_, _) =>
        {
            _timer.Stop();
            Pomodoro.Changed -= Refresh;
        };
        Loaded += (_, _) =>
        {
            _lastMove = Environment.TickCount64;
            _timer.Start();
            Refresh();
        };
    }

    private void Refresh()
    {
        var idle = Pomodoro.Phase == PomodoroPhase.Idle;
        if (!idle)
        {
            WhatText.Text = Pomodoro.PhaseName(Pomodoro.Phase) + (Pomodoro.Running ? string.Empty : Lang.T(" · en attente"));
            TimeText.Text = Clock(Pomodoro.Remaining);
            BarText.Text = AsciiFx.ProgressBar(Pomodoro.Progress, 30);
            NoteText.Text = Pomodoro.Phase == PomodoroPhase.Focus
                ? Lang.T("Une seule chose à la fois. Tu t'en sors très bien.")
                : Lang.T("Lève-toi, étire-toi, bois un verre d'eau.");
        }
        else if (_block() is { } block)
        {
            WhatText.Text = "■ " + block.Name;
            var left = block.End is { } end ? end - DateTime.Now : (TimeSpan?)null;
            TimeText.Text = left is { } l ? Clock(l) : "∞";
            BarText.Text = string.Empty;
            NoteText.Text = Lang.T("Une seule chose à la fois. Tu t'en sors très bien.");
        }
        else
        {
            WhatText.Text = Lang.T("rien ne tourne pour l'instant");
            TimeText.Text = DateTime.Now.ToString("HH:mm");
            BarText.Text = string.Empty;
            NoteText.Text = Lang.T("Lance un focus quand tu veux.");
        }

        PlayButton.Content = Lang.T(Pomodoro.Running ? "pause" : idle ? "> lancer un focus" : "reprendre");
        PlayButton.IsEnabled = !Pomodoro.Running || Pomodoro.CanPause;
        SkipButton.Visibility = StopButton.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
        GoalLine.Text = Pomodoro.Settings.DailyGoal > 0
            ? Lang.T("objectif du jour") + " · " + Pomodoro.GoalText + (Pomodoro.GoalReached ? " ★" : string.Empty)
            : string.Empty;

        // The buttons fade away a few seconds after the mouse stops.
        var still = Environment.TickCount64 - _lastMove > 3000;
        Controls.Visibility = still ? Visibility.Hidden : Visibility.Visible;
        Cursor = still ? Cursors.None : null;
    }

    /// <summary>« 25:00 », or « 1:30:00 » past an hour.</summary>
    private static string Clock(TimeSpan left)
    {
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        return left.TotalHours >= 1 ? $"{(int)left.TotalHours}:{left:mm\\:ss}" : left.ToString(@"mm\:ss");
    }

    private void OnPlayClick(object sender, RoutedEventArgs e)
    {
        if (Pomodoro.Running) Pomodoro.Pause();
        else StartRequested?.Invoke();
        Refresh();
    }

    private void OnSkipClick(object sender, RoutedEventArgs e)
    {
        Pomodoro.Skip();
        Refresh();
    }

    private void OnStopClick(object sender, RoutedEventArgs e)
    {
        Pomodoro.Stop();
        Refresh();
    }

    private void OnLeaveClick(object sender, RoutedEventArgs e) => Close();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None) return;
        switch (e.Key)
        {
            case Key.Escape:
            case Key.F:
                Close();
                break;
            case Key.Space:
                // Same as the button: pause, or start (the main window confirms a strict start).
                if (Pomodoro.Running) { if (Pomodoro.CanPause) Pomodoro.Pause(); }
                else StartRequested?.Invoke();
                Refresh();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (Controls.Visibility == Visibility.Visible && Environment.TickCount64 - _lastMove < 1000) return;
        _lastMove = Environment.TickCount64;
        Controls.Visibility = Visibility.Visible;
        Cursor = null;
    }
}
