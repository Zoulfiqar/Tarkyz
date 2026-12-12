using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Tarkyz.UI.Views;

/// <summary>
/// A small counter just above the clock: the Pomodoro under way, or the block in progress and
/// its end. Shown only when something runs, and only if the user turned it on. It never takes
/// the keyboard away from the app being used; a click opens Tarkyz.
/// </summary>
public partial class ClockWidget : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>The block in progress that ends last, given by the main window. Null when none.</summary>
    public (string Name, DateTime? End)? Block { get; set; }

    public event Action? OpenRequested;

    public ClockWidget()
    {
        InitializeComponent();
        Lang.Translate(this);
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        SizeChanged += (_, _) => PlaceNearTheClock();
        Profile.Changed += Refresh;
    }

    private void PlaceNearTheClock()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 12;
        Top = area.Bottom - ActualHeight - 12;
    }

    public void Refresh()
    {
        string? what = null, time = null;
        if (Pomodoro.Phase != PomodoroPhase.Idle)
        {
            what = "◔ " + Pomodoro.PhaseName(Pomodoro.Phase) + (Pomodoro.Running ? string.Empty : Lang.T(" · en attente"));
            time = Clock(Pomodoro.Remaining);
        }
        else if (Block is { } block)
        {
            what = "■ " + block.Name;
            time = block.End is { } end ? Clock(end - DateTime.Now) : "∞";
        }

        if (!Profile.Current.ClockWidget || what == null)
        {
            if (IsVisible) Hide();
            return;
        }
        WhatText.Text = what;
        TimeText.Text = time;
        if (!IsVisible) Show();
    }

    /// <summary>« 24:59 », or « 1:20:00 » past an hour.</summary>
    private static string Clock(TimeSpan left)
    {
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        return left.TotalHours >= 1 ? $"{(int)left.TotalHours}:{left:mm\\:ss}" : left.ToString(@"mm\:ss");
    }

    private void OnClick(object sender, MouseButtonEventArgs e) => OpenRequested?.Invoke();
}
