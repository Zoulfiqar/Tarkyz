using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Tarkyz.Core.Models;
using Tarkyz.UI.Controls;

namespace Tarkyz.UI.Views;

/// <summary>Pomodoro settings, shown as a glass panel inside the main window.</summary>
public partial class PomodoroOptions : UserControl
{
    private readonly List<BlockRule> _rules;
    private string? _ruleId;
    private int _goal;

    public event Action? Finished;

    public PomodoroOptions(IEnumerable<BlockRule> rules)
    {
        InitializeComponent();
        Lang.Translate(this);
        _rules = rules.Where(r => r.Enabled).ToList();

        var s = Pomodoro.Settings;
        _ruleId = _rules.Any(r => r.Id == s.RuleId) ? s.RuleId : null;
        Fill(s.Focus, s.ShortBreak, s.LongBreak, s.Cycles);
        AutoBreakBox.IsChecked = s.AutoBreak;
        AutoFocusBox.IsChecked = s.AutoFocus;
        SoundBox.IsChecked = s.Sound;
        NotifyBox.IsChecked = s.Notify;
        _goal = s.DailyGoal;

        foreach (var p in Pomodoro.Presets)
            PresetPanel.Children.Add(Choice($"{Lang.T(p.Name)} {p.Focus}/{p.ShortBreak}", () => Fill(p.Focus, p.ShortBreak, p.LongBreak, p.Cycles)));
        ShowRules();
        ShowGoals();
    }

    /// <summary>A few round amounts: a goal is a direction, not a stopwatch.</summary>
    private void ShowGoals()
    {
        GoalChoices.Children.Clear();
        foreach (var minutes in new[] { 0, 60, 120, 180, 240, 360, 480 })
        {
            var button = Choice(minutes == 0 ? Lang.T("aucun") : Pomodoro.Duration(minutes), () =>
            {
                _goal = minutes;
                ShowGoals();
            });
            if (minutes == _goal) button.SetResourceReference(StyleProperty, "Btn.Primary");
            GoalChoices.Children.Add(button);
        }
    }

    private void Fill(int focus, int shortBreak, int longBreak, int cycles)
    {
        FocusBox.Text = focus.ToString();
        ShortBox.Text = shortBreak.ToString();
        LongBox.Text = longBreak.ToString();
        CyclesBox.Text = cycles.ToString();
    }

    private void ShowRules()
    {
        RulePanel.Children.Clear();
        AddRule(null, Lang.T("rien (minuteur seul)"));
        foreach (var rule in _rules) AddRule(rule.Id, (rule.StrictMode ? "[■] " : string.Empty) + rule.Name);
        StrictHint.Visibility = _rules.Any(r => r.Id == _ruleId && r.StrictMode) ? Visibility.Visible : Visibility.Collapsed;

        void AddRule(string? id, string label)
        {
            var button = Choice(label, () =>
            {
                _ruleId = id;
                ShowRules();
            });
            if (id == _ruleId) button.SetResourceReference(StyleProperty, "Btn.Primary");
            RulePanel.Children.Add(button);
        }
    }

    private static Button Choice(string label, Action onClick)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 5, 10, 5) };
        AsciiFx.SetHoverArrow(button, false);
        button.Click += (_, _) => onClick();
        return button;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (!Read(FocusBox, 1, 240, out var focus) || !Read(ShortBox, 1, 120, out var shortBreak)
            || !Read(LongBox, 1, 240, out var longBreak))
        {
            ErrorText.Text = Lang.T("Les durées s'écrivent en minutes : 240 au plus, et 120 pour la pause.");
            return;
        }
        if (!Read(CyclesBox, 1, 12, out var cycles))
        {
            ErrorText.Text = Lang.T("Choisis entre 1 et 12 focus avant la longue pause.");
            return;
        }

        var s = Pomodoro.Settings;
        s.Focus = focus;
        s.ShortBreak = shortBreak;
        s.LongBreak = longBreak;
        s.Cycles = cycles;
        s.RuleId = _ruleId;
        s.AutoBreak = AutoBreakBox.IsChecked == true;
        s.AutoFocus = AutoFocusBox.IsChecked == true;
        s.Sound = SoundBox.IsChecked == true;
        s.Notify = NotifyBox.IsChecked == true;
        s.DailyGoal = _goal;
        Pomodoro.SaveSettings();
        Finished?.Invoke();
    }

    private static bool Read(TextBox box, int min, int max, out int value) =>
        int.TryParse(box.Text.Trim(), out value) && value >= min && value <= max;

    private void OnCancelClick(object sender, RoutedEventArgs e) => Finished?.Invoke();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finished?.Invoke();
    }
}
