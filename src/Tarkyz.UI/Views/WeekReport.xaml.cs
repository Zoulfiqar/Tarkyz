using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Tarkyz.UI.Views;

/// <summary>The last seven days: screen time, focus, attempts on blocked sites, days held.</summary>
public partial class WeekReport : UserControl
{
    private const double ChartHeight = 160;
    private static CultureInfo French => Lang.Culture;

    public event Action? Finished;

    public WeekReport()
    {
        InitializeComponent();
        Lang.Translate(this);
        Loaded += (_, _) => Focus(); // so that Escape closes the panel

        var days = Enumerable.Range(0, 7).Select(i => DateTime.Today.AddDays(i - 6)).ToArray();
        ShowFigures(days);
        ShowChart(days);
        ShowApps(days);
    }

    private void ShowFigures(DateTime[] days)
    {
        var name = Profile.Current.Name;
        var average = Average(days);
        var before = Average(days.Select(d => d.AddDays(-7)).ToArray());

        var hello = name.Length > 0 ? Lang.Pick($"{name}, voilà tes sept derniers jours.", $"{name}, here are your last seven days.") : Lang.T("Voilà tes sept derniers jours.");
        if (average is { } now && before is { } then && then.TotalMinutes >= 1)
        {
            var change = now - then;
            hello += Math.Abs(change.TotalMinutes) < 5 ? Lang.T(" Comme la semaine d'avant.")
                : change < TimeSpan.Zero ? Lang.Pick($" {Duration(-change)} de moins par jour que la semaine d'avant : bravo.", $" {Duration(-change)} less a day than the week before: well done.")
                : Lang.Pick($" {Duration(change)} de plus par jour que la semaine d'avant.", $" {Duration(change)} more a day than the week before.");
        }
        IntroText.Text = hello;

        AverageText.Text = average is { } a ? Duration(a) : "–";

        var focus = days.Sum(Pomodoro.DoneOn);
        FocusText.Text = Pomodoro.Duration(days.Sum(Pomodoro.MinutesOn));
        FocusLabel.Text = Lang.Pick($"de concentration, {focus} focus {(focus > 1 ? "terminés" : "terminé")}",
            $"of focus, {focus} {(focus == 1 ? "period" : "periods")} finished");

        var attempts = Attempts.Over(days);
        AttemptsText.Text = attempts?.ToString() ?? "–";
        AttemptsLabel.Text = attempts == null ? Lang.T("tentatives évitées (il faut l'extension)")
            : Lang.T(attempts > 1 ? "tentatives évitées" : "tentative évitée");

        var streak = DaysHeld.Current;
        StreakText.Text = streak.ToString();
        StreakLabel.Text = Lang.T(streak > 1 ? "jours tenus de suite" : "jour tenu de suite");
    }

    /// <summary>Average over the days with data; null when there is none.</summary>
    private static TimeSpan? Average(DateTime[] days)
    {
        var used = days.Where(ScreenTime.HasDataOn).ToList();
        return used.Count == 0 ? null : TimeSpan.FromSeconds(used.Average(d => ScreenTime.TotalOn(d).TotalSeconds));
    }

    private void ShowChart(DateTime[] days)
    {
        var target = Profile.Current.TargetHours;
        var hours = days.Select(d => ScreenTime.TotalOn(d).TotalHours).ToArray();
        var longest = hours.Max();
        // A little headroom, for the value written above the tallest bar.
        var scale = ChartHeight / (Math.Max(1, Math.Max(longest, target)) * 1.15);

        for (var i = 0; i < days.Length; i++)
        {
            var day = days[i];
            var today = day == DateTime.Today;
            var time = ScreenTime.TotalOn(day);
            var known = ScreenTime.HasDataOn(day);

            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            // Only the bars that matter are labelled; the others speak on hover.
            if (known && (today || hours[i] == longest))
                column.Children.Add(Label(Duration(time), "Text.Label", HorizontalAlignment.Center, new Thickness(0, 0, 0, 3)));
            var bar = new Border { Width = 26, Height = known ? Math.Max(2, hours[i] * scale) : 0, CornerRadius = new CornerRadius(4, 4, 0, 0) };
            bar.SetResourceReference(Border.BackgroundProperty, "Moss");
            column.Children.Add(bar);

            var sentence = $"{day.ToString("dddd d MMMM", French)} : {(known ? Duration(time) : Lang.T("rien"))}";
            // The whole column answers the mouse, not just the bar.
            var cell = new Grid { Background = Brushes.Transparent, ToolTip = sentence };
            ToolTipService.SetInitialShowDelay(cell, 150);
            AutomationProperties.SetName(cell, sentence);
            cell.Children.Add(column);
            Bars.Children.Add(cell);

            var label = Label(today ? Lang.T("auj.") : day.ToString("ddd", French).TrimEnd('.'), "Text.Label", HorizontalAlignment.Center, new Thickness(0));
            if (today)
            {
                label.FontWeight = FontWeights.Bold;
                label.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            }
            Days.Children.Add(label);
        }

        if (target <= 0) return;
        TargetLine.Visibility = TargetLabel.Visibility = Visibility.Visible;
        TargetLine.Margin = new Thickness(0, 0, 0, target * scale);
        TargetLabel.Margin = new Thickness(8, 0, 0, target * scale - 8);
        TargetLabel.Text = Lang.Pick($"limite {target:0} h", $"{target:0} h limit");
    }

    private void ShowApps(DateTime[] days)
    {
        var top = ScreenTime.TopApps(days, 6).Where(a => a.Time.TotalMinutes >= 1).ToList();
        if (top.Count == 0)
        {
            Apps.Children.Add(Label("Pas encore de chiffres : reviens demain.", "Text.Small", HorizontalAlignment.Left, new Thickness(0)));
            return;
        }

        foreach (var (app, time) in top)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var value = Label(Duration(time), "Text.Label", HorizontalAlignment.Right, new Thickness(12, 0, 0, 0));
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            var name = Label(app, "Text.Body", HorizontalAlignment.Left, new Thickness(0));
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            row.Children.Add(name);
            Apps.Children.Add(row);
        }
    }

    private static TextBlock Label(string text, string style, HorizontalAlignment alignment, Thickness margin)
    {
        var block = new TextBlock { Text = Lang.T(text), HorizontalAlignment = alignment, Margin = margin };
        block.SetResourceReference(StyleProperty, style);
        return block;
    }

    private static string Duration(TimeSpan t) =>
        t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min" : $"{(int)t.TotalHours} h {t.Minutes:00}";

    private void OnCloseClick(object sender, RoutedEventArgs e) => Finished?.Invoke();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finished?.Invoke();
    }
}
