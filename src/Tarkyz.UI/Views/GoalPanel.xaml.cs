using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Tarkyz.UI.Controls;

namespace Tarkyz.UI.Views;

/// <summary>« mon objectif »: a positive goal, time each day for what matters.</summary>
public partial class GoalPanel : UserControl
{
    private static readonly string[] Ideas = { "lecture", "code", "révisions", "dessin", "musique", "langues", "écriture" };

    private readonly HashSet<string> _apps;
    private bool _focus;

    public event Action? Finished;

    public GoalPanel()
    {
        InitializeComponent();
        Lang.Translate(this);

        var profile = Profile.Current;
        NameBox.Text = profile.GoalName;
        MinutesBox.Text = profile.GoalMinutes > 0 ? profile.GoalMinutes.ToString() : "60";
        _apps = new HashSet<string>(profile.GoalApps, StringComparer.OrdinalIgnoreCase);
        _focus = profile.GoalFocus || !profile.HasGoal;
        RemoveButton.Visibility = profile.HasGoal ? Visibility.Visible : Visibility.Collapsed;

        foreach (var idea in Ideas)
            NameChoices.Children.Add(Choice(Lang.T(idea), () => NameBox.Text = Lang.T(idea)));
        ShowApps();
        Loaded += (_, _) => NameBox.Focus();
    }

    /// <summary>The Pomodoro focus, then the apps used this month, the most used first.</summary>
    private void ShowApps()
    {
        AppChoices.Children.Clear();
        AddChoice(Lang.T("◔ mes focus Pomodoro"), _focus, () => _focus = !_focus);

        var used = ScreenTime.TopApps(Enumerable.Range(0, 30).Select(d => DateTime.Today.AddDays(-d)), 18).Select(a => a.App);
        foreach (var app in _apps.Concat(used).Distinct(StringComparer.OrdinalIgnoreCase).Take(24).ToList())
            AddChoice(app, _apps.Contains(app), () => { if (!_apps.Remove(app)) _apps.Add(app); });

        void AddChoice(string label, bool on, Action toggle)
        {
            var button = Choice(label, () =>
            {
                toggle();
                ShowApps();
            });
            if (on) button.SetResourceReference(StyleProperty, "Btn.Primary");
            AppChoices.Children.Add(button);
        }
    }

    private static Button Choice(string label, Action onClick)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 5, 10, 5) };
        AsciiFx.SetHoverArrow(button, false);
        button.Click += (_, _) => onClick();
        return button;
    }

    private void OnQuickMinutesClick(object sender, RoutedEventArgs e) =>
        MinutesBox.Text = (string)((Button)sender).Content;

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var name = new string(NameBox.Text.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length == 0)
        {
            ErrorText.Text = Lang.T("Donne un nom à ton objectif, par exemple « lecture ».");
            return;
        }
        if (!int.TryParse(MinutesBox.Text.Trim(), out var minutes) || minutes is < 5 or > 720)
        {
            ErrorText.Text = Lang.T("Le temps s'écrit en minutes, entre 5 et 720.");
            return;
        }
        if (_apps.Count == 0 && !_focus)
        {
            ErrorText.Text = Lang.T("Choisis au moins une appli, ou tes focus Pomodoro.");
            return;
        }

        var profile = Profile.Current.Copy();
        profile.GoalName = name;
        profile.GoalMinutes = minutes;
        profile.GoalApps = _apps.ToList();
        profile.GoalFocus = _focus;
        Profile.Save(profile);
        Finished?.Invoke();
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        var profile = Profile.Current.Copy();
        profile.GoalName = string.Empty;
        profile.GoalMinutes = 0;
        profile.GoalApps = new List<string>();
        profile.GoalFocus = false;
        Profile.Save(profile);
        Finished?.Invoke();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Finished?.Invoke();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finished?.Invoke();
    }
}
