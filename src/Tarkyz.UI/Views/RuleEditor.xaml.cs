using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using Tarkyz.Core.Blocking;
using Tarkyz.Core.Ipc;
using Tarkyz.Core.Models;
using Tarkyz.Core.Strict;
using Tarkyz.UI.Controls;

namespace Tarkyz.UI.Views;

/// <summary>Create / edit a rule, shown as a glass panel inside the main window.</summary>
public partial class RuleEditor : UserControl
{
    private readonly BlockRule _rule;
    private readonly bool _isNew;
    private readonly bool _isLocked;
    private readonly ObservableCollection<string> _apps;
    private readonly ObservableCollection<string> _domains;
    private readonly HashSet<string> _hidden;
    private List<AppSuggestion> _catalog = new();

    /// <summary>A site in the list. A discreet one only gives its name when the mouse is over it.</summary>
    private sealed record SiteChip(string Domain, bool Hidden, bool CanChange)
    {
        public string Text => Hidden ? BlockedSite.HiddenName : Domain;
        public string Eye => Hidden ? "○" : "◉";
        public Visibility EyeVisibility => CanChange ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Raised once, when the panel should go away. True = the rule was saved.</summary>
    public event Action<bool>? Finished;

    public RuleEditor(BlockRule? existing)
    {
        InitializeComponent();
        Lang.Translate(this);

        _isNew = existing == null;
        _rule = existing ?? new BlockRule { Name = string.Empty };
        _isLocked = !_isNew && RuleEngine.IsLocked(_rule);

        _apps = new ObservableCollection<string>(_rule.BlockedApps);
        _domains = new ObservableCollection<string>(_rule.IsExam ? _rule.AllowedDomains : _rule.BlockedDomains);
        _hidden = new HashSet<string>(_rule.HiddenDomains);
        ExamBox.IsChecked = _rule.IsExam;
        AdultBox.IsChecked = _rule.BlockAdult;
        ShowExam();
        AppsList.ItemsSource = _apps;
        _domains.CollectionChanged += (_, _) =>
        {
            ShowSites();
            ShowQuickSites();
        };
        ShowQuickSites();

        AsciiFx.SetDecodeText(HeaderText, _isNew ? "> nouvelle règle"
            : Lang.Pick($"> {(_isLocked ? "renforcer" : "modifier")} « {_rule.Name} »", $"> {(_isLocked ? "strengthen" : "edit")} “{_rule.Name}”"));
        NameBox.Text = _rule.Name;
        StrictModeBox.IsChecked = _rule.StrictMode;
        LimitBox.Text = _rule.DailyLimitMinutes?.ToString() ?? string.Empty;

        if (_rule.Schedule != null)
        {
            foreach (var (toggle, day) in DayToggles()) toggle.IsChecked = _rule.Schedule.Days.Contains(day);
            StartTimeBox.Text = _rule.Schedule.StartTime.ToString(@"hh\:mm");
            EndTimeBox.Text = _rule.Schedule.EndTime.ToString(@"hh\:mm");
        }

        if (_isNew)
        {
            ReadyRules.ItemsSource = Profile.Current.ReadyMadeRules();
            ReadyPanel.Visibility = Visibility.Visible;
        }

        if (_isLocked)
        {
            // The service ignores these fields while the rule is locked; say so up front.
            LockedHint.Visibility = Visibility.Visible;
            SchedulePanel.IsEnabled = false;
            LimitPanel.IsEnabled = false;
            StrictModeBox.IsEnabled = false;
            ExamBox.IsEnabled = false;
            AdultBox.IsEnabled = !_rule.BlockAdult; // adding is allowed
        }

        Loaded += async (_, _) =>
        {
            NameBox.Focus();
            _catalog = await AppCatalog.ScanAsync();
            if (AppInput.IsKeyboardFocused) UpdateSuggestions();
        };
    }

    private (ToggleButton Toggle, DayOfWeek Day)[] DayToggles() => new[]
    {
        (DayMon, DayOfWeek.Monday), (DayTue, DayOfWeek.Tuesday), (DayWed, DayOfWeek.Wednesday),
        (DayThu, DayOfWeek.Thursday), (DayFri, DayOfWeek.Friday), (DaySat, DayOfWeek.Saturday),
        (DaySun, DayOfWeek.Sunday)
    };

    /// <summary>Fills the form in; nothing is created before « enregistrer ».</summary>
    private void OnReadyRuleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Profile.Proposal ready }) return;
        var rule = ready.Rule;

        NameBox.Text = rule.Name;
        ExamBox.IsChecked = false;
        _hidden.Clear();
        _apps.Clear();
        foreach (var app in rule.BlockedApps) _apps.Add(app);
        _domains.Clear();
        foreach (var domain in rule.BlockedDomains) _domains.Add(domain);

        LimitBox.Text = rule.DailyLimitMinutes?.ToString() ?? string.Empty;
        foreach (var (toggle, day) in DayToggles()) toggle.IsChecked = rule.Schedule?.Days.Contains(day) == true;
        StartTimeBox.Text = rule.Schedule?.StartTime.ToString(@"hh\:mm") ?? "09:00";
        EndTimeBox.Text = rule.Schedule?.EndTime.ToString(@"hh\:mm") ?? "18:00";

        ReadyWhy.Text = ready.Why;
        ReadyWhy.Visibility = Visibility.Visible;
        ClearError();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (SuggestionBox.Visibility == Visibility.Visible) HideSuggestions(); // first Escape closes the list
        else Finished?.Invoke(false);
    }

    // ---------- app suggestions ----------

    private void OnAppInputTextChanged(object sender, TextChangedEventArgs e) => UpdateSuggestions();

    private void OnAppInputLostFocus(object sender, KeyboardFocusChangedEventArgs e) => HideSuggestions();

    private void UpdateSuggestions()
    {
        var text = AppInput.Text;
        var matches = AppCatalog.Match(_catalog, text, _apps);
        if (matches.Count == 0)
        {
            HideSuggestions();
            return;
        }

        SuggestionList.ItemsSource = matches;
        // Preselect the best match, unless an exact .exe is being typed: Enter then keeps it as is.
        SuggestionList.SelectedIndex = text.TrimEnd().EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? -1 : 0;
        SuggestionBox.Visibility = Visibility.Visible;
    }

    private void HideSuggestions()
    {
        SuggestionBox.Visibility = Visibility.Collapsed;
        SuggestionList.ItemsSource = null;
    }

    private void OnSuggestionClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: AppSuggestion app }) return;
        e.Handled = true;
        AddApp(app.Exe);
        AppInput.Focus();
    }

    private void OnAppInputKeyDown(object sender, KeyEventArgs e)
    {
        var open = SuggestionBox.Visibility == Visibility.Visible;
        switch (e.Key)
        {
            case Key.Down when open:
                SuggestionList.SelectedIndex = Math.Min(SuggestionList.Items.Count - 1, SuggestionList.SelectedIndex + 1);
                e.Handled = true;
                break;
            case Key.Up when open:
                SuggestionList.SelectedIndex = Math.Max(-1, SuggestionList.SelectedIndex - 1);
                e.Handled = true;
                break;
            case Key.Enter:
                AddApp(open && SuggestionList.SelectedItem is AppSuggestion app ? app.Exe : AppInput.Text);
                e.Handled = true;
                break;
        }
    }

    // ---------- apps ----------

    private void OnAddAppClick(object sender, RoutedEventArgs e) => AddApp(AppInput.Text);

    /// <summary>Returns false when it cannot be blocked (the error is shown).</summary>
    private bool AddApp(string raw)
    {
        var value = raw.Trim().Trim('"');
        if (value.Length == 0) return true;

        // « Bloc-notes » typed in full means notepad.exe.
        var known = _catalog.FirstOrDefault(a => a.Name.Equals(value, StringComparison.CurrentCultureIgnoreCase));
        if (known != null) value = known.Exe;
        else if (!Path.IsPathRooted(value) && !value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) value += ".exe";

        if (RuleGuard.CleanApp(value) is not { } exe)
        {
            ShowError("Tarkyz ne peut pas bloquer ça : Windows en a besoin, ou ce n'est pas une application.");
            return false;
        }
        value = exe;

        if (!_apps.Contains(value, StringComparer.OrdinalIgnoreCase)) _apps.Add(value);
        AppInput.Clear();
        HideSuggestions();
        ClearError();
        return true;
    }

    private void OnBrowseExeClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = Lang.T("Exécutables (*.exe)|*.exe"),
            Title = Lang.T("Choisir une application à bloquer")
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true) AddApp(dialog.FileName);
    }

    private void OnRemoveAppClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string app }) return;
        if (_isLocked && _rule.BlockedApps.Contains(app))
        {
            ShowError("Règle verrouillée : impossible de retirer une app pendant qu'elle est active.");
            return;
        }
        _apps.Remove(app);
    }

    // ---------- sites ----------

    private void OnDomainInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        AddDomain(DomainInput.Text);
        e.Handled = true;
    }

    private bool IsExam => ExamBox.IsChecked == true;

    private void OnExamChanged(object sender, RoutedEventArgs e) => ShowExam();

    /// <summary>In exam mode, the same list holds the sites that stay open.</summary>
    private void ShowExam()
    {
        SitesLabel.Text = Lang.T(IsExam ? "◇ sites autorisés (tout le reste est bloqué)" : "◆ sites");
        ExamHint.Visibility = IsExam ? Visibility.Visible : Visibility.Collapsed;
        AdultPanel.Visibility = IsExam ? Visibility.Collapsed : Visibility.Visible; // everything else is closed already
        HiddenPanel.Visibility = AdultPanel.Visibility;
        ShowSites();
    }

    private void ShowSites() => DomainsList.ItemsSource = _domains.Select(d =>
    {
        var adult = AdultSites.Covers(d);
        return new SiteChip(d, !IsExam && (adult || _hidden.Contains(d)), !IsExam && !adult);
    }).ToList();

    private void OnHideDomainClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string domain }) return;
        if (!_hidden.Remove(domain)) _hidden.Add(domain);
        ShowSites();
    }

    /// <summary>Every day, from 00:00 to 00:00: the rule never stops on its own.</summary>
    private void OnAlwaysClick(object sender, RoutedEventArgs e)
    {
        foreach (var (toggle, _) in DayToggles()) toggle.IsChecked = true;
        StartTimeBox.Text = "00:00";
        EndTimeBox.Text = "00:00";
    }

    private void ShowQuickSites() =>
        QuickSites.ItemsSource = SiteCatalog.Popular.Where(s => !_domains.Contains(s.Domain)).ToList();

    private void OnQuickSiteClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string domain }) AddDomain(domain);
    }

    private void OnAddDomainClick(object sender, RoutedEventArgs e) => AddDomain(DomainInput.Text);

    /// <summary>Returns false when the text is not a usable domain (the error is shown).</summary>
    private bool AddDomain(string raw)
    {
        var value = NormalizeDomain(raw);
        if (value.Length == 0) return true;
        if (!value.Contains('.')) value = SiteCatalog.FindByName(raw) ?? value; // « youtube » is enough
        // A site allowed is never written to the hosts file: Microsoft sites and localhost may be allowed.
        if (!IsExam && DomainName.IsProtected(value))
        {
            ShowError("Tarkyz ne bloque pas ce site : ton PC en a besoin pour rester à jour et protégé.");
            return false;
        }
        if (!value.Contains('.') && !(IsExam && value == "localhost"))
        {
            ShowError("Un site s'écrit avec son domaine complet, par exemple youtube.com.");
            return false;
        }

        if ((IsExam ? DomainName.CleanAllowed(value) : DomainName.Clean(value)) is not { } domain)
        {
            ShowError("Cette adresse n'est pas valable. Écris-la comme youtube.com.");
            return false;
        }

        if (_isLocked && IsExam && !_rule.AllowedDomains.Contains(domain))
        {
            ShowError("Règle verrouillée : impossible d'autoriser un site de plus pendant qu'elle est active.");
            return false;
        }

        if (!IsExam && HiddenBox.IsChecked == true) _hidden.Add(domain);
        if (!_domains.Contains(domain)) _domains.Add(domain);
        else ShowSites(); // already there, but maybe discreet from now on
        DomainInput.Clear();
        ClearError();
        return true;
    }

    /// <summary>Accepts a pasted URL: « https://www.youtube.com/watch?v=… » becomes « youtube.com ».</summary>
    private static string NormalizeDomain(string raw)
    {
        var value = raw.Trim().ToLowerInvariant();
        var scheme = value.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) value = value[(scheme + 3)..];
        var cut = value.IndexOfAny(new[] { '/', '?', '#', ':' });
        if (cut >= 0) value = value[..cut];
        if (value.StartsWith("www.", StringComparison.Ordinal)) value = value[4..];
        return value.Trim('.');
    }

    private void OnRemoveDomainClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string domain }) return;
        if (_isLocked && !IsExam && _rule.BlockedDomains.Contains(domain))
        {
            ShowError("Règle verrouillée : impossible de retirer un site pendant qu'elle est active.");
            return;
        }
        _hidden.Remove(domain);
        _domains.Remove(domain);
    }

    private void OnQuickLimitClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string minutes }) LimitBox.Text = minutes;
    }

    // ---------- save ----------

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        // Anything still typed in the inputs counts, so nothing gets silently dropped.
        if (!AddApp(AppInput.Text) || !AddDomain(DomainInput.Text)) return;

        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            ShowError("Donne un nom à la règle.");
            NameBox.Focus();
            return;
        }

        var days = DayToggles().Where(d => d.Toggle.IsChecked == true).Select(d => d.Day).ToList();
        Schedule? schedule = null;
        if (days.Count > 0)
        {
            if (!TimeSpan.TryParse(StartTimeBox.Text, out var start) || !TimeSpan.TryParse(EndTimeBox.Text, out var end)
                || start < TimeSpan.Zero || end < TimeSpan.Zero
                || start >= TimeSpan.FromDays(1) || end >= TimeSpan.FromDays(1))
            {
                ShowError("Heures invalides : écris-les comme 09:00 et 18:00.");
                return;
            }
            schedule = new Schedule { Days = days, StartTime = start, EndTime = end };
        }

        if (IsExam && _domains.Count == 0)
        {
            ShowError("La liste blanche a besoin d'au moins un site autorisé.");
            return;
        }

        int? limit = null;
        if (LimitBox.Text.Trim().Length > 0)
        {
            if (!int.TryParse(LimitBox.Text.Trim(), out var minutes) || minutes is < 1 or > 1439)
            {
                ShowError("La limite s'écrit en minutes, par exemple 30.");
                return;
            }
            if (_apps.Count == 0 && _domains.Count == 0 && AdultBox.IsChecked != true)
            {
                ShowError("La limite compte le temps passé sur les applis et les sites de la règle : ajoutes-en au moins un.");
                return;
            }
            if (IsExam)
            {
                ShowError("La liste blanche ne se combine pas avec une limite par jour.");
                return;
            }
            limit = minutes;
        }

        // A copy, so the card keeps showing the real rule if the service refuses the change.
        var updated = new BlockRule
        {
            Id = _rule.Id,
            CreatedUtc = _rule.CreatedUtc,
            Enabled = _rule.Enabled,
            ManuallyActive = _rule.ManuallyActive,
            ManualSessionEndsUtc = _rule.ManualSessionEndsUtc,
            ManualSessionStartedUtc = _rule.ManualSessionStartedUtc,
            Name = NameBox.Text.Trim(),
            BlockedApps = _apps.ToList(),
            BlockedDomains = IsExam ? new List<string>() : _domains.ToList(),
            HiddenDomains = IsExam ? new List<string>() : _hidden.ToList(),
            BlockAdult = !IsExam && AdultBox.IsChecked == true,
            AllowedDomains = IsExam ? _domains.ToList() : new List<string>(),
            StrictMode = StrictModeBox.IsChecked == true,
            Schedule = schedule,
            DailyLimitMinutes = limit
        };

        SaveButton.IsEnabled = false; // a double click must not create the rule twice
        var response = await App.ServiceClient.SendAsync(new IpcMessage
        {
            Command = _isNew ? IpcCommand.CreateRule : IpcCommand.UpdateRule,
            Rule = updated
        });
        SaveButton.IsEnabled = true;

        if (response is { Success: true })
        {
            Finished?.Invoke(true);
            return;
        }

        ShowError(response?.ResultCode switch
        {
            "DeniedStrictModeActive" => "Règle verrouillée : on peut seulement ajouter des apps et des sites. Pour le reste, passe par l'urgence.",
            "NotFound" => "Cette règle n'existe plus.",
            _ => "Impossible d'enregistrer : le service Tarkyz ne répond pas."
        });
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Finished?.Invoke(false);

    // Cleared first so the same message shows again if the same mistake is repeated.
    private void ClearError() => AsciiFx.SetTypeText(ErrorText, null);

    private void ShowError(string message)
    {
        ClearError();
        AsciiFx.SetTypeText(ErrorText, message);
    }
}
