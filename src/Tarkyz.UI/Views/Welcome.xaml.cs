using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;
using Tarkyz.UI.Controls;

namespace Tarkyz.UI.Views;

/// <summary>
/// The questions of the first launch (reopened later from « mon profil »): name, goals,
/// time on the PC, distractions, then rules that fit the answers.
/// </summary>
public partial class Welcome : UserControl
{
    private const int StepCount = 5;

    private static readonly (string Label, double Hours)[] Guesses =
    {
        ("moins de 2 h", 1.5), ("2 à 4 h", 3), ("4 à 6 h", 5), ("6 à 8 h", 7), ("plus de 8 h", 9)
    };

    private static readonly (string Label, double Hours)[] Targets =
    {
        ("1 h", 1), ("2 h", 2), ("3 h", 3), ("4 h", 4), ("6 h", 6), ("8 h", 8), ("sans limite", 0)
    };

    private readonly Profile _profile = Profile.Current.Copy();
    private readonly bool _first = Profile.IsFirstLaunch;
    private readonly HashSet<string> _existing;
    private readonly HashSet<string> _refused = new();
    private List<Profile.Proposal> _proposals = new();
    private int _step = 1;

    public event Action? Finished;

    /// <param name="existingRules">Names of the rules already there, which are not proposed again.</param>
    public Welcome(IEnumerable<string> existingRules)
    {
        InitializeComponent();
        Lang.Translate(this);
        _existing = existingRules.ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        SkipButton.Content = Lang.T(_first ? "passer" : "annuler");
        Loaded += (_, _) => ShowStep();
    }

    private void ShowStep()
    {
        Body.Children.Clear();
        Scroller.ScrollToTop();
        ErrorText.Visibility = Visibility.Collapsed;
        StepText.Text = new string('●', _step) + new string('○', StepCount - _step);
        BackButton.Visibility = _step > 1 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Content = Lang.T(_step < StepCount ? "> continuer" : "> c'est parti");

        switch (_step)
        {
            case 1: ShowName(); break;
            case 2: ShowGoals(); break;
            case 3: ShowTime(); break;
            case 4: ShowDistractions(); break;
            default: ShowRules(); break;
        }
    }

    private void Ask(string question, string help)
    {
        AsciiFx.SetDecodeText(QuestionText, question);
        HelpText.Text = Lang.T(help);
    }

    // ---------- 1. name ----------

    private void ShowName()
    {
        Ask(_first ? "Bienvenue. Comment tu t'appelles ?" : "Comment tu t'appelles ?",
            "Quelques questions pour que Tarkyz te ressemble. Tes réponses restent sur ce PC.");

        var box = new TextBox { Text = _profile.Name, MaxLength = 24, FontSize = 18, Padding = new Thickness(12, 10, 12, 10) };
        System.Windows.Automation.AutomationProperties.SetName(box, Lang.T("Ton prénom"));
        box.TextChanged += (_, _) => _profile.Name = box.Text.Trim();
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            OnNextClick(box, new RoutedEventArgs());
        };
        Body.Children.Add(box);
        box.Focus();
        box.CaretIndex = box.Text.Length;
    }

    // ---------- 2. goals ----------

    private void ShowGoals()
    {
        Ask(_profile.Name.Length > 0 ? Lang.Pick($"Qu'est-ce que tu veux changer, {_profile.Name} ?", $"What would you like to change, {_profile.Name}?") : "Qu'est-ce que tu veux changer ?",
            "Choisis tout ce qui te parle.");

        var panel = new WrapPanel();
        foreach (var (key, label, _) in Profile.AllGoals) panel.Children.Add(Toggle(label, key, _profile.Goals));
        Body.Children.Add(panel);
    }

    // ---------- 3. time ----------

    private void ShowTime()
    {
        Ask("Combien de temps passes-tu sur le PC ?", "À la louche, par jour. Tarkyz comptera ensuite le vrai chiffre.");

        var result = Text("Text.Body", string.Empty, new Thickness(0, 18, 0, 0));
        void Update()
        {
            var (now, target) = (_profile.GuessedHours, _profile.TargetHours);
            result.Text = now <= 0 ? string.Empty
                : target > 0 && target < now
                    ? Lang.Pick($"En passant à {target:0} h, tu récupères environ {Math.Round((now - target) * 365 / 24):0} jours entiers par an.",
                        $"Going down to {target:0} h, you get back about {Math.Round((now - target) * 365 / 24):0} whole days a year.")
                    : Lang.Pick($"Cela fait environ {Math.Round(now * 365 / 24):0} jours entiers par an.",
                        $"That is about {Math.Round(now * 365 / 24):0} whole days a year.");
        }

        Body.Children.Add(OneOf(Guesses, () => _profile.GuessedHours, h => _profile.GuessedHours = h, Update));
        Body.Children.Add(Text("Text.Heading", "Et tu voudrais ne pas dépasser ?", new Thickness(0, 18, 0, 10)));
        Body.Children.Add(OneOf(Targets, () => _profile.TargetHours, h => _profile.TargetHours = h, Update));
        Body.Children.Add(result);
        Update();
    }

    // ---------- 4. distractions ----------

    private void ShowDistractions()
    {
        Ask("Qu'est-ce qui t'attrape le plus ?", "Ce sont les sites et les applis que tes règles bloqueront.");

        foreach (var (kind, title) in new[]
                 {
                     (Profile.Kind.Social, "réseaux"), (Profile.Kind.Video, "vidéos"),
                     (Profile.Kind.Messages, "messages"), (Profile.Kind.Games, "jeux")
                 })
        {
            Body.Children.Add(Text("Text.Label", title, new Thickness(0, 4, 0, 6)));
            var panel = new WrapPanel();
            foreach (var d in Profile.AllDistractions.Where(d => d.Kind == kind))
                panel.Children.Add(Toggle(d.Label, d.Key, _profile.Distractions));
            Body.Children.Add(panel);
        }
    }

    // ---------- 5. rules ----------

    private void ShowRules()
    {
        _proposals = _profile.SuggestRules().Where(p => !_existing.Contains(p.Rule.Name)).ToList();
        if (_proposals.Count == 0)
        {
            Ask("Tout est prêt.", "Les règles qui te correspondent existent déjà.");
            return;
        }

        Ask(_profile.Name.Length > 0 ? Lang.Pick($"Voilà tes règles, {_profile.Name}.", $"Here are your rules, {_profile.Name}.") : "Voilà tes règles.",
            "Garde celles qui te plaisent. Tu pourras les modifier ou les supprimer quand tu veux.");

        foreach (var (rule, why) in _proposals)
        {
            var label = new StackPanel();
            label.Children.Add(Text("Text.Heading", rule.Name, new Thickness(0)));
            label.Children.Add(Text("Text.Small", why, new Thickness(0, 2, 0, 0)));
            label.Children.Add(Text("Text.Small", Lang.T("Bloque : ") + What(rule), new Thickness(0, 2, 0, 0)));
            if (rule.Schedule?.IsActiveAt(DateTime.Now) == true)
            {
                var soon = Text("Text.Small", "Elle commence tout de suite : les applis ouvertes se ferment après une minute.", new Thickness(0, 2, 0, 0));
                soon.SetResourceReference(TextBlock.ForegroundProperty, "Berry");
                label.Children.Add(soon);
            }

            var name = rule.Name;
            var keep = new CheckBox { Content = label, IsChecked = !_refused.Contains(name), Margin = new Thickness(0, 0, 0, 16) };
            System.Windows.Automation.AutomationProperties.SetName(keep, name);
            keep.SetResourceReference(StyleProperty, "AsciiSwitch");
            keep.Click += (_, _) =>
            {
                if (keep.IsChecked == true) _refused.Remove(name);
                else _refused.Add(name);
            };
            Body.Children.Add(keep);
        }
    }

    private static string What(BlockRule rule)
    {
        var names = Profile.AllDistractions
            .Where(d => (d.Domain != null && rule.BlockedDomains.Contains(d.Domain)) || d.Apps.Any(rule.BlockedApps.Contains))
            .Select(d => d.Label);
        return string.Join(", ", names);
    }

    // ---------- pieces ----------

    private static TextBlock Text(string style, string text, Thickness margin)
    {
        var block = new TextBlock { Text = Lang.T(text) };
        block.SetResourceReference(StyleProperty, style);
        block.Margin = margin;
        return block;
    }

    private ToggleButton Choice(string label) => new()
    {
        Style = (Style)FindResource("Choice"),
        Content = new TextBlock { Text = Lang.T(label), Margin = new Thickness(14, 0, 14, 0) }
    };

    /// <summary>A choice that adds its key to the list, or takes it away.</summary>
    private ToggleButton Toggle(string label, string key, List<string> chosen)
    {
        var button = Choice(label);
        button.IsChecked = chosen.Contains(key);
        button.Click += (_, _) =>
        {
            chosen.Remove(key);
            if (button.IsChecked == true) chosen.Add(key);
        };
        return button;
    }

    private WrapPanel OneOf((string Label, double Hours)[] options, Func<double> get, Action<double> set, Action changed)
    {
        var panel = new WrapPanel();
        foreach (var (label, hours) in options)
        {
            var button = Choice(label);
            button.Tag = hours;
            button.IsChecked = get() == hours;
            button.Click += (_, _) =>
            {
                set(hours);
                foreach (ToggleButton other in panel.Children) other.IsChecked = other.Tag.Equals(hours);
                changed();
            };
            panel.Children.Add(button);
        }
        return panel;
    }

    // ---------- moving on ----------

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_step == 1) return;
        _step--;
        ShowStep();
    }

    private async void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_step < StepCount)
        {
            _step++;
            ShowStep();
            return;
        }

        NextButton.IsEnabled = BackButton.IsEnabled = SkipButton.IsEnabled = false; // a double click must not create rules twice
        var allDone = true;
        foreach (var proposal in _proposals.Where(p => !_refused.Contains(p.Rule.Name)))
        {
            // Already created by a first try that stopped half way.
            if (_existing.Contains(proposal.Rule.Name)) continue;

            IpcMessage? response = null;
            try
            {
                response = await App.ServiceClient.SendAsync(new IpcMessage { Command = IpcCommand.CreateRule, Rule = proposal.Rule });
            }
            catch
            {
                // Service unreachable: handled just below.
            }
            if (response is not { Success: true })
            {
                allDone = false;
                break;
            }

            _existing.Add(proposal.Rule.Name);
            if (proposal.Rule.Name == Profile.FocusRuleName && Pomodoro.Settings.RuleId == null && response.Rule != null)
            {
                Pomodoro.Settings.RuleId = response.Rule.Id;
                Pomodoro.SaveSettings();
            }
        }
        NextButton.IsEnabled = BackButton.IsEnabled = SkipButton.IsEnabled = true;

        Profile.Save(_profile);
        if (allDone)
        {
            Finished?.Invoke();
            return;
        }

        ErrorText.Text = Lang.T("Le service Tarkyz ne répond pas : les règles n'ont pas toutes été créées. Tes réponses sont gardées ; réessaie, ou ferme et reviens par « mon profil ».");
        ErrorText.Visibility = Visibility.Visible;
        SkipButton.Content = Lang.T("fermer");
    }

    private void OnSkipClick(object sender, RoutedEventArgs e)
    {
        // Skipped at the first launch: what was answered so far counts, and nothing is asked again.
        if (_first && Profile.IsFirstLaunch) Profile.Save(_profile);
        Finished?.Invoke();
    }
}
